import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { LoyaltyAdmin, defaultApi, type LoyaltyApi } from './LoyaltyAdmin';
import type { PricingConfigDto } from './PricingAdmin';
import { STAFF_SESSION_KEY } from './StaffSignIn';

afterEach(() => {
  vi.unstubAllGlobals();
  sessionStorage.clear();
});

const cfg: PricingConfigDto = {
  version: 1, effectiveFrom: '2026-12-01', giftTerms: '', discountCapPct: 30, addOnPrices: [], fees: [], discountEligibility: [],
  loyaltyRates: [{ tierCode: 'ESSENTIAL', earnRate: 1 }, { tierCode: 'SIGNATURE', earnRate: 1.5 }, { tierCode: 'PREMIUM', earnRate: 2 }],
};

const makeApi = (over: Partial<LoyaltyApi> = {}): LoyaltyApi => ({
  load: vi.fn().mockResolvedValue({ kind: 'ok', value: { active: cfg, versions: [] } }),
  save: vi.fn().mockResolvedValue({ kind: 'ok', config: cfg, auditEntryId: 'e1' }),
  ...over,
});

const show = (api: LoyaltyApi) => render(<MemoryRouter><LoyaltyAdmin api={api} /></MemoryRouter>);
const setRate = (label: string, value: string) => fireEvent.change(screen.getByLabelText(label), { target: { value } });

describe('LoyaltyAdmin (SCR-059)', () => {
  it('shows the loading state first', () => {
    show(makeApi({ load: () => new Promise(() => {}) }));
    expect(screen.getByRole('status')).toHaveAttribute('aria-busy', 'true');
  });

  it('shows the three tier rates and the effective date hint', async () => {
    show(makeApi());
    expect(await screen.findByRole('heading', { name: 'Loyalty rules' })).toBeInTheDocument();
    expect(screen.getByLabelText('Essential')).toHaveValue(1);
    expect(screen.getByLabelText('Signature')).toHaveValue(1.5);
    expect(screen.getByLabelText('Premium')).toHaveValue(2);
    expect(screen.getByText('Applies only to orders completed on or after this date.')).toBeInTheDocument();
  });

  it('shows forbidden, sign-in and load error states', async () => {
    const a = show(makeApi({ load: vi.fn().mockResolvedValue({ kind: 'forbidden' }) }));
    expect(await screen.findByText('Not permitted (403)')).toBeInTheDocument();
    a.unmount();
    const b = show(makeApi({ load: vi.fn().mockResolvedValue({ kind: 'unauthenticated' }) }));
    expect(await screen.findByRole('link', { name: 'Staff sign-in' })).toBeInTheDocument();
    b.unmount();
    show(makeApi({ load: vi.fn().mockRejectedValue(new Error('x')) }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Could not load loyalty rules.');
  });

  it('saves the rates with an effective date and confirms (AC-087)', async () => {
    const api = makeApi();
    show(api);
    await screen.findByLabelText('Premium');
    setRate('Premium', '2.5');
    setRate('Effective date', '2027-01-02');
    await userEvent.click(screen.getByRole('button', { name: 'Save rates' }));
    expect(await screen.findByRole('status')).toHaveTextContent('Rates saved. They are placeholders you can change any time.');
    expect(api.save).toHaveBeenCalledWith({
      effectiveFrom: '2027-01-02',
      loyaltyRates: [{ tierCode: 'ESSENTIAL', earnRate: 1 }, { tierCode: 'SIGNATURE', earnRate: 1.5 }, { tierCode: 'PREMIUM', earnRate: 2.5 }],
    });
  });

  it('blocks a higher tier earning less with the prototype message', async () => {
    const api = makeApi();
    show(api);
    await screen.findByLabelText('Premium');
    setRate('Premium', '0.8');
    await userEvent.click(screen.getByRole('button', { name: 'Save rates' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('A higher tier cannot earn fewer points than a lower tier (Premium 0.8 is below Signature 1.5).');
    expect(api.save).not.toHaveBeenCalled();
  });

  it('blocks Signature below Essential', async () => {
    show(makeApi());
    await screen.findByLabelText('Signature');
    setRate('Signature', '0.5');
    await userEvent.click(screen.getByRole('button', { name: 'Save rates' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('(Signature 0.5 is below Essential 1)');
  });

  it.each([['Essential', ''], ['Essential', '101'], ['Signature', '1.23456']])('blocks %s = %j', async (label, value) => {
    const api = makeApi();
    show(api);
    await screen.findByLabelText(label);
    setRate(label, value);
    await userEvent.click(screen.getByRole('button', { name: 'Save rates' }));
    expect(await screen.findByRole('alert')).toHaveTextContent(`Enter points per dollar from 0 to 100 for ${label}.`);
    expect(api.save).not.toHaveBeenCalled();
  });

  it('requires an effective date', async () => {
    const api = makeApi();
    show(api);
    await screen.findByLabelText('Effective date');
    setRate('Effective date', '');
    await userEvent.click(screen.getByRole('button', { name: 'Save rates' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Enter the effective date.');
  });

  it.each([
    [{ kind: 'rateOrder', message: 'A higher tier cannot earn fewer points than a lower tier.' }, 'A higher tier cannot earn fewer'],
    [{ kind: 'invalid', errors: { loyaltyRates: 'Bad rate.' } }, 'Bad rate.'],
    [{ kind: 'forbidden' }, 'You do not have permission'],
    [{ kind: 'unauthenticated' }, 'Your session has expired'],
  ])('shows the server outcome %j as an alert', async (result, text) => {
    show(makeApi({ save: vi.fn().mockResolvedValue(result) }));
    await screen.findByLabelText('Premium');
    await userEvent.click(screen.getByRole('button', { name: 'Save rates' }));
    expect(await screen.findByRole('alert')).toHaveTextContent(text);
  });

  it('shows an alert when saving throws and re-enables the button', async () => {
    show(makeApi({ save: vi.fn().mockRejectedValue(new Error('x')) }));
    await screen.findByLabelText('Premium');
    await userEvent.click(screen.getByRole('button', { name: 'Save rates' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Could not save the rates.');
    await waitFor(() => expect(screen.getByRole('button', { name: 'Save rates' })).toBeEnabled());
  });
});

describe('defaultApi', () => {
  it('loads and saves through the shared pricing config endpoint', async () => {
    sessionStorage.setItem(STAFF_SESSION_KEY, JSON.stringify({ accessToken: 't' }));
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ status: 200, json: () => Promise.resolve({ active: cfg, versions: [], config: cfg, auditEntryId: 'e' }) }));
    expect(await defaultApi.load()).toEqual({ kind: 'ok', value: { active: cfg, versions: [], config: cfg, auditEntryId: 'e' } });
    expect((await defaultApi.save({ effectiveFrom: '2027-01-02' })).kind).toBe('ok');
  });
});
