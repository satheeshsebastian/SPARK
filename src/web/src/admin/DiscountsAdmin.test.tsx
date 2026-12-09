import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { DiscountsAdmin, defaultApi, type DiscountRuleRow, type DiscountsApi } from './DiscountsAdmin';
import type { PricingConfigDto } from './PricingAdmin';
import { STAFF_SESSION_KEY } from './StaffSignIn';

afterEach(() => {
  vi.unstubAllGlobals();
  sessionStorage.clear();
});

const cfg: PricingConfigDto = {
  version: 3, effectiveFrom: '2026-12-01', giftTerms: '', discountCapPct: 20, addOnPrices: [], fees: [],
  discountEligibility: [{ ruleId: 'r2', eligible: false }], loyaltyRates: [],
};
const rules: DiscountRuleRow[] = [
  { id: 'r2', name: 'Multi-season', type: 'MULTI_SEASON', value: 7.5, minCount: 2, validTo: '', priority: 2 },
  { id: 'r1', name: 'First booking', type: 'FIRST_TIME', value: 10, minCount: 0, validTo: '2027-12-31', priority: 1 },
  { id: 'r3', name: 'Promo', type: 'PROMO', value: 5, minCount: 0, validTo: '2027-03-31', priority: 3 },
  { id: 'r4', name: 'Multi-home', type: 'MULTI_HOME', value: 8, minCount: 2, validTo: '2027-03-31', priority: 4 },
  { id: 'r5', name: 'Multi-year', type: 'MULTI_YEAR', value: 6, minCount: 2, validTo: '2027-03-31', priority: 5 },
];

const makeApi = (over: Partial<DiscountsApi> = {}): DiscountsApi => ({
  load: vi.fn().mockResolvedValue({ kind: 'ok', value: { view: { active: cfg, versions: [] }, rules } }),
  save: vi.fn().mockResolvedValue({ kind: 'ok', config: { ...cfg, version: 4, discountCapPct: 25 }, auditEntryId: 'e1' }),
  ...over,
});

const show = (api: DiscountsApi) => render(<MemoryRouter><DiscountsAdmin api={api} /></MemoryRouter>);

describe('DiscountsAdmin (SCR-058)', () => {
  it('shows the loading state first', () => {
    show(makeApi({ load: () => new Promise(() => {}) }));
    expect(screen.getByRole('status')).toHaveAttribute('aria-busy', 'true');
  });

  it('shows the cap and the rules in ascending priority with eligibility', async () => {
    show(makeApi());
    expect(await screen.findByRole('heading', { name: 'Discounts and cap' })).toBeInTheDocument();
    expect(screen.getByLabelText('Discount cap (% of subtotal)')).toHaveValue(20);
    const rows = screen.getAllByRole('row').slice(1);
    expect(rows.map((r) => r.textContent)).toEqual([
      expect.stringContaining('First booking'),
      expect.stringContaining('Multi-season'),
      expect.stringContaining('Promo'),
      expect.stringContaining('Multi-home'),
      expect.stringContaining('Multi-year'),
    ]);
    expect(screen.getByRole('row', { name: /First booking 10% New customers.*Dec 31, 2027/ })).toBeInTheDocument();
    expect(screen.getByRole('row', { name: /Multi-season 7\.5% 2\+ seasons/ })).toBeInTheDocument();
    expect(screen.getByRole('row', { name: /Multi-home 8% 2\+ homes/ })).toBeInTheDocument();
    expect(screen.getByRole('row', { name: /Multi-year 6% 2\+ years/ })).toBeInTheDocument();
    expect(screen.getByLabelText('Multi-season eligible')).not.toBeChecked();
    expect(screen.getByLabelText('First booking eligible')).toBeChecked();
  });

  it('shows the empty rules state', async () => {
    show(makeApi({ load: vi.fn().mockResolvedValue({ kind: 'ok', value: { view: { active: cfg, versions: [] }, rules: [] } }) }));
    expect(await screen.findByText('No discount rules yet')).toBeInTheDocument();
  });

  it('shows forbidden, sign-in and load error states', async () => {
    const a = show(makeApi({ load: vi.fn().mockResolvedValue({ kind: 'forbidden' }) }));
    expect(await screen.findByText('Not permitted (403)')).toBeInTheDocument();
    a.unmount();
    const b = show(makeApi({ load: vi.fn().mockResolvedValue({ kind: 'unauthenticated' }) }));
    expect(await screen.findByRole('link', { name: 'Staff sign-in' })).toBeInTheDocument();
    b.unmount();
    show(makeApi({ load: vi.fn().mockRejectedValue(new Error('x')) }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Could not load discounts.');
  });

  it('saves the cap effective today and confirms with the audit note (AC-087, AC-089)', async () => {
    const api = makeApi();
    show(api);
    fireEvent.change(await screen.findByLabelText('Discount cap (% of subtotal)'), { target: { value: '25' } });
    await userEvent.click(screen.getByRole('button', { name: 'Save cap' }));
    expect(await screen.findByRole('status')).toHaveTextContent('Cap saved. Effective immediately for new carts. Audit entry created.');
    expect(api.save).toHaveBeenCalledWith({ effectiveFrom: new Date().toISOString().slice(0, 10), discountCapPct: 25 });
    expect(screen.getByLabelText('Discount cap (% of subtotal)')).toHaveValue(25);
  });

  it.each(['150', '-1', '', '10.123'])('blocks the cap %j with the prototype error', async (value) => {
    const api = makeApi();
    show(api);
    fireEvent.change(await screen.findByLabelText('Discount cap (% of subtotal)'), { target: { value } });
    await userEvent.click(screen.getByRole('button', { name: 'Save cap' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Cap must be between 0 and 100.');
    expect(api.save).not.toHaveBeenCalled();
  });

  it('saves eligibility for every rule', async () => {
    const api = makeApi();
    show(api);
    await userEvent.click(await screen.findByLabelText('Multi-season eligible'));
    await userEvent.click(screen.getByRole('button', { name: 'Save eligibility' }));
    expect(await screen.findByRole('status')).toHaveTextContent('Eligibility saved.');
    const body = vi.mocked(api.save).mock.calls[0][0];
    expect(body.discountEligibility).toHaveLength(5);
    expect(body.discountEligibility).toContainEqual({ ruleId: 'r2', eligible: true });
  });

  it.each([
    [{ kind: 'invalid', errors: { discountCapPct: 'Cap must be between 0 and 100.' } }, 'Cap must be between 0 and 100.'],
    [{ kind: 'forbidden' }, 'You do not have permission'],
    [{ kind: 'unauthenticated' }, 'Your session has expired'],
    [{ kind: 'rateOrder', message: 'order' }, 'order'],
  ])('shows the server outcome %j as an alert', async (result, text) => {
    show(makeApi({ save: vi.fn().mockResolvedValue(result) }));
    await screen.findByLabelText('Discount cap (% of subtotal)');
    await userEvent.click(screen.getByRole('button', { name: 'Save cap' }));
    expect(await screen.findByRole('alert')).toHaveTextContent(text);
  });

  it('shows an alert when saving throws and re-enables the button', async () => {
    show(makeApi({ save: vi.fn().mockRejectedValue(new Error('x')) }));
    await screen.findByLabelText('Discount cap (% of subtotal)');
    await userEvent.click(screen.getByRole('button', { name: 'Save cap' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Could not save.');
    await waitFor(() => expect(screen.getByRole('button', { name: 'Save cap' })).toBeEnabled());
  });
});

describe('defaultApi', () => {
  const stubAll = (map: Record<string, { status: number; body: unknown }>) =>
    vi.stubGlobal('fetch', vi.fn((url: string) => {
      const hit = map[url] ?? { status: 500, body: {} };
      return Promise.resolve({ status: hit.status, json: () => Promise.resolve(hit.body) });
    }));
  const signIn = () => sessionStorage.setItem(STAFF_SESSION_KEY, JSON.stringify({ accessToken: 't' }));
  const view = { active: cfg, versions: [] };

  it('loads the config and the rules', async () => {
    signIn();
    stubAll({
      '/api/v1/admin/pricing/config': { status: 200, body: view },
      '/api/v1/admin/discount-rules': {
        status: 200,
        body: { rules: [{ id: 'r1', name: 'First', type: 'FIRST_TIME', value: 10, eligibility: { minCount: 0 }, validTo: '2027-12-31', priority: 1 }, { id: 'r2', name: 'No elig', type: 'PROMO', value: 5, validTo: '', priority: 2 }] },
      },
    });
    expect(await defaultApi.load()).toEqual({
      kind: 'ok',
      value: {
        view,
        rules: [
          { id: 'r1', name: 'First', type: 'FIRST_TIME', value: 10, minCount: 0, validTo: '2027-12-31', priority: 1 },
          { id: 'r2', name: 'No elig', type: 'PROMO', value: 5, minCount: 0, validTo: '', priority: 2 },
        ],
      },
    });
  });

  it('maps guard statuses and failures', async () => {
    signIn();
    stubAll({ '/api/v1/admin/pricing/config': { status: 403, body: {} } });
    expect(await defaultApi.load()).toEqual({ kind: 'forbidden' });
    stubAll({ '/api/v1/admin/pricing/config': { status: 200, body: view }, '/api/v1/admin/discount-rules': { status: 500, body: {} } });
    await expect(defaultApi.load()).rejects.toThrow();
  });
});
