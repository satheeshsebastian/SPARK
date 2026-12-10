import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { UnauthorizedError } from './Profile';
import { Installments, defaultInstallmentsApi, type InstallmentPlan, type InstallmentsApi } from './Installments';

const money = (minor: number) => ({ amount: minor / 100, minor, currency: 'USD' });

const plan = (over: Partial<InstallmentPlan> = {}): InstallmentPlan => ({
  id: 'p1',
  orderId: 'o1',
  orderNumber: 'SP-1A2B3C4D',
  total: money(272790),
  installments: [
    { sequence: 1, label: 'Christmas 2026', amount: money(90930), dueDate: '2026-12-08', status: 'PAID', paidUtc: '2026-12-08T15:00:00Z', failureReason: null },
    { sequence: 2, label: 'Spring 2027', amount: money(90930), dueDate: '2027-03-01', status: 'SCHEDULED', paidUtc: null, failureReason: null },
    { sequence: 3, label: 'Fall 2027', amount: money(90930), dueDate: '2027-09-01', status: 'SCHEDULED', paidUtc: null, failureReason: null },
  ],
  autoRenew: {
    optedIn: true, active: true, consentUtc: '2026-12-08T15:00:00Z', termsVersion: '2026-12', revokedUtc: null, terms: 'Renewal is opt-in.', currentTermsVersion: '2026-12',
  },
  pastDue: null,
  ...over,
});

const revoked = () => plan({ autoRenew: { ...plan().autoRenew, active: false, revokedUtc: '2026-12-10T10:00:00Z' } });
const pastDue = () => {
  const p = plan();
  const failed = { ...p.installments[1], status: 'PAST_DUE' as const, failureReason: 'declined' };
  return plan({ installments: [p.installments[0], failed, p.installments[2]], pastDue: failed });
};

const makeApi = (plans: InstallmentPlan[] = [plan()]): InstallmentsApi => ({
  list: vi.fn().mockResolvedValue(plans),
  setAutoRenew: vi.fn().mockResolvedValue(revoked()),
});

const show = (api: InstallmentsApi) =>
  render(
    <MemoryRouter initialEntries={['/installments']}>
      <Routes>
        <Route path="/installments" element={<Installments api={api} />} />
        <Route path="/signin" element={<h1>Sign in page</h1>} />
      </Routes>
    </MemoryRouter>,
  );

afterEach(() => {
  vi.unstubAllGlobals();
  sessionStorage.clear();
});

describe('Installments (SCR-030)', () => {
  it('shows the loading state first', () => {
    show({ list: () => new Promise(() => {}), setAutoRenew: vi.fn() });
    expect(screen.getByText('Loading schedule...')).toBeInTheDocument();
  });

  it('AC-110: shows the schedule with amounts, due dates and statuses', async () => {
    show(makeApi());

    expect(await screen.findByRole('heading', { name: 'Installments for SP-1A2B3C4D' })).toBeInTheDocument();
    const table = screen.getByRole('table', { name: 'Payment schedule' });
    expect(table).toHaveTextContent('Mar 1, 2027');
    expect(table).toHaveTextContent('$909.30');
    expect(screen.getByText('Paid')).toBeInTheDocument();
    expect(screen.getAllByText('Scheduled')).toHaveLength(2);
    expect(screen.getByRole('region', { name: 'Installments SP-1A2B3C4D: default state' })).toBeInTheDocument();
  });

  it('AC-111: shows the consent date and terms version and revokes with one click, leaving the schedule', async () => {
    const user = userEvent.setup();
    const api = makeApi();
    show(api);

    expect(await screen.findByText(/Status: On\. Consent saved Dec 8, 2026 \(terms 2026-12\)/)).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Revoke auto-renew' }));

    expect(api.setAutoRenew).toHaveBeenCalledWith('p1', false, undefined);
    expect(await screen.findByText('Auto-renew revoked. No renewal will be charged. Your current schedule is unchanged.')).toBeInTheDocument();
    expect(screen.getByText('Auto-renew is off. You can opt in again at any time.')).toBeInTheDocument();
    expect(screen.getByRole('table', { name: 'Payment schedule' })).toBeInTheDocument();
    expect(screen.getByRole('region', { name: 'Installments SP-1A2B3C4D: revoked state' })).toBeInTheDocument();
  });

  it('AC-111: the customer can opt in again with the current terms version', async () => {
    const user = userEvent.setup();
    const api = makeApi([revoked()]);
    (api.setAutoRenew as ReturnType<typeof vi.fn>).mockResolvedValue(plan());
    show(api);

    await user.click(await screen.findByRole('button', { name: /Opt in to auto-renew \(terms 2026-12\)/ }));

    expect(api.setAutoRenew).toHaveBeenCalledWith('p1', true, '2026-12');
    expect(await screen.findByText('Auto-renew is on. You can revoke it at any time.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Revoke auto-renew' })).toBeInTheDocument();
  });

  it('does not offer opt-in once every installment is paid', async () => {
    const paid = plan().installments.map((i) => ({ ...i, status: 'PAID' as const }));
    show(makeApi([plan({ installments: paid, autoRenew: { ...plan().autoRenew, optedIn: false, active: false, consentUtc: null, termsVersion: null } })]));

    expect(await screen.findByText('Auto-renew is off. You can opt in again at any time.')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Opt in/ })).not.toBeInTheDocument();
  });

  it('AC-112: explains a past-due installment and says the order is not cancelled', async () => {
    show(makeApi([pastDue()]));

    expect(await screen.findByRole('alert')).toHaveTextContent('Installment 2 ($909.30) could not be charged. Your order is not cancelled.');
    expect(screen.getByRole('link', { name: 'Update payment method' })).toBeInTheDocument();
    expect(screen.getByText('Past due')).toBeInTheDocument();
    expect(screen.getByRole('region', { name: 'Installments SP-1A2B3C4D: past due state' })).toBeInTheDocument();
  });

  it('shows an error if saving the choice fails and keeps the state', async () => {
    const user = userEvent.setup();
    const api = makeApi();
    (api.setAutoRenew as ReturnType<typeof vi.fn>).mockRejectedValue(new Error('x'));
    show(api);

    await user.click(await screen.findByRole('button', { name: 'Revoke auto-renew' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('We could not save your auto-renew choice');
    expect(screen.getByRole('button', { name: 'Revoke auto-renew' })).toBeEnabled();
  });

  it('shows the empty and error states', async () => {
    const empty = show(makeApi([]));
    expect(await screen.findByText('No installment plans')).toBeInTheDocument();
    empty.unmount();

    show({ list: vi.fn().mockRejectedValue(new Error('x')), setAutoRenew: vi.fn() });
    expect(await screen.findByRole('alert')).toHaveTextContent('We could not load your installments');
  });

  it('sends a signed-out customer to sign in', async () => {
    show({ list: vi.fn().mockRejectedValue(new UnauthorizedError()), setAutoRenew: vi.fn() });

    expect(await screen.findByRole('heading', { name: 'Sign in page' })).toBeInTheDocument();
  });

  it('sends a customer who got signed out while saving to sign in', async () => {
    const user = userEvent.setup();
    const api = makeApi();
    (api.setAutoRenew as ReturnType<typeof vi.fn>).mockRejectedValue(new UnauthorizedError());
    show(api);

    await user.click(await screen.findByRole('button', { name: 'Revoke auto-renew' }));

    expect(await screen.findByRole('heading', { name: 'Sign in page' })).toBeInTheDocument();
  });

  it('defaultApi lists plans and sets auto-renew with the customer credential', async () => {
    sessionStorage.setItem('spark.session', JSON.stringify({ refreshToken: 'tok' }));
    const fetchMock = vi
      .fn()
      .mockResolvedValueOnce({ status: 200, ok: true, json: async () => ({ items: [plan()] }) })
      .mockResolvedValueOnce({ status: 200, ok: true, json: async () => revoked() })
      .mockResolvedValueOnce({ status: 401, ok: false })
      .mockResolvedValueOnce({ status: 500, ok: false });
    vi.stubGlobal('fetch', fetchMock);

    expect(await defaultInstallmentsApi.list()).toHaveLength(1);
    expect((await defaultInstallmentsApi.setAutoRenew('p1', true, '2026-12')).id).toBe('p1');
    await expect(defaultInstallmentsApi.list()).rejects.toBeInstanceOf(UnauthorizedError);
    await expect(defaultInstallmentsApi.setAutoRenew('p1', false)).rejects.toThrow('Could not save auto-renew');

    expect(fetchMock.mock.calls[0][0]).toBe('/api/v1/me/installments');
    expect(fetchMock.mock.calls[1][0]).toBe('/api/v1/me/installments/p1/auto-renew');
    expect((fetchMock.mock.calls[1][1] as RequestInit).method).toBe('PUT');
    expect(JSON.parse((fetchMock.mock.calls[1][1] as RequestInit).body as string)).toEqual({ optIn: true, termsVersion: '2026-12' });
    expect((fetchMock.mock.calls[0][1] as RequestInit).headers).toMatchObject({ Authorization: 'Bearer tok' });
  });
});
