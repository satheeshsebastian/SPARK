import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { UnauthorizedError } from './Profile';
import { PayOptions, defaultPayOptionsApi, formatDue, type PayOptionsApi, type PaymentOptions } from './PayOptions';

const money = (minor: number) => ({ amount: minor / 100, minor, currency: 'USD' });

const options = (over: Partial<PaymentOptions> = {}): PaymentOptions => ({
  validationId: 'v1',
  total: money(231655),
  installmentsEligible: true,
  full: { mode: 'FULL', dueNow: money(231655), schedule: [{ sequence: 1, label: 'Today', season: '', year: 2026, amount: money(231655), dueDate: '2026-12-08' }] },
  installments: {
    mode: 'INSTALLMENTS',
    dueNow: money(77219),
    schedule: [
      { sequence: 1, label: 'Christmas 2026', season: 'Christmas', year: 2026, amount: money(77219), dueDate: '2026-12-08' },
      { sequence: 2, label: 'Spring 2027', season: 'Spring', year: 2027, amount: money(77218), dueDate: '2027-03-01' },
      { sequence: 3, label: 'Fall 2027', season: 'Fall', year: 2027, amount: money(77218), dueDate: '2027-09-01' },
    ],
  },
  renewalTerms: 'Renewal is opt-in.',
  termsVersion: '2026-12',
  ...over,
});

const makeApi = (o: PaymentOptions = options()): PayOptionsApi => ({
  load: vi.fn().mockResolvedValue(o),
  start: vi.fn().mockResolvedValue('/pay/hosted?session=s1'),
});

const show = (api: PayOptionsApi) =>
  render(
    <MemoryRouter initialEntries={['/payment-options']}>
      <Routes>
        <Route path="/payment-options" element={<PayOptions api={api} />} />
        <Route path="/pay/hosted" element={<h1>Hosted page</h1>} />
        <Route path="/cart" element={<h1>Cart page</h1>} />
        <Route path="/signin" element={<h1>Sign in page</h1>} />
        <Route path="/checkout" element={<h1>Checkout page</h1>} />
      </Routes>
    </MemoryRouter>,
  );

beforeEach(() => sessionStorage.setItem('spark.checkoutValidationId', 'v1'));
afterEach(() => {
  vi.unstubAllGlobals();
  sessionStorage.clear();
});

describe('PayOptions (SCR-022)', () => {
  it('shows the loading state first', () => {
    show({ load: () => new Promise(() => {}), start: vi.fn() });
    expect(screen.getByText('Loading payment options...')).toBeInTheDocument();
  });

  it('AC-109: shows both options with the amount due today and pay in full selected', async () => {
    show(makeApi());

    expect(await screen.findByRole('heading', { name: 'Choose how to pay' })).toBeInTheDocument();
    expect(await screen.findByRole('radio', { name: /Pay in full - \$2,316\.55 today/ })).toBeChecked();
    expect(screen.getByRole('radio', { name: /Installments - \$772\.19 today, then 2 more before each season/ })).not.toBeChecked();
    expect(screen.getByText('One payment of $2,316.55 now. No renewal.')).toBeInTheDocument();
    expect(screen.getByRole('complementary', { name: 'Due today' })).toHaveTextContent('$2,316.55');
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });

  it('AC-110: choosing installments shows the complete schedule that adds up to the total', async () => {
    const user = userEvent.setup();
    show(makeApi());
    await user.click(await screen.findByRole('radio', { name: /Installments/ }));

    const table = screen.getByRole('table', { name: 'Installment schedule' });
    expect(table).toHaveTextContent('Christmas 2026');
    expect(table).toHaveTextContent('Mar 1, 2027');
    expect(table).toHaveTextContent('Sep 1, 2027');
    expect(screen.getByText(/Total of installments: \$2,316\.55 \(tax included\)/)).toBeInTheDocument();
    expect(screen.getByRole('complementary', { name: 'Due today' })).toHaveTextContent('$772.19');
  });

  it('AC-111: auto-renew is not ticked by default', async () => {
    const user = userEvent.setup();
    show(makeApi());
    await user.click(await screen.findByRole('radio', { name: /Installments/ }));

    expect(screen.getByRole('checkbox', { name: /Opt in to auto-renew/ })).not.toBeChecked();
    expect(screen.getByRole('checkbox', { name: 'I accept the payment schedule and renewal terms.' })).not.toBeChecked();
    expect(screen.getByText('Terms version 2026-12')).toBeInTheDocument();
  });

  it('blocks installments until the terms are accepted and shows the error state', async () => {
    const user = userEvent.setup();
    const api = makeApi();
    show(api);
    await user.click(await screen.findByRole('radio', { name: /Installments/ }));

    await user.click(screen.getByRole('button', { name: 'Continue to secure payment' }));

    expect(screen.getByRole('alert')).toHaveTextContent('Accept the payment schedule and renewal terms to continue.');
    expect(screen.getByRole('region', { name: 'Payment options: error state' })).toBeInTheDocument();
    expect(api.start).not.toHaveBeenCalled();
  });

  it('starts an installment payment with the auto-renew choice and goes to the hosted page', async () => {
    const user = userEvent.setup();
    const api = makeApi();
    show(api);
    await user.click(await screen.findByRole('radio', { name: /Installments/ }));
    await user.click(screen.getByRole('checkbox', { name: /Opt in to auto-renew/ }));
    await user.click(screen.getByRole('checkbox', { name: 'I accept the payment schedule and renewal terms.' }));

    await user.click(screen.getByRole('button', { name: 'Continue to secure payment' }));

    expect(api.start).toHaveBeenCalledWith({ validationId: 'v1', payMode: 'INSTALLMENTS', autoRenewOptIn: true });
    expect(await screen.findByRole('heading', { name: 'Hosted page' })).toBeInTheDocument();
  });

  it('pays in full without terms and never sends auto-renew', async () => {
    const user = userEvent.setup();
    const api = makeApi();
    show(api);

    await user.click(await screen.findByRole('button', { name: 'Continue to secure payment' }));

    expect(api.start).toHaveBeenCalledWith({ validationId: 'v1', payMode: 'FULL', autoRenewOptIn: false });
  });

  it('offers pay in full only when the cart is a single season', async () => {
    show(makeApi(options({ installmentsEligible: false, installments: null })));

    expect(await screen.findByRole('radio', { name: /Pay in full/ })).toBeChecked();
    expect(screen.queryByRole('radio', { name: /Installments/ })).not.toBeInTheDocument();
    expect(screen.getByText(/Installments are available when your order covers more than one season/)).toBeInTheDocument();
  });

  it('shows an error when starting payment fails and lets the customer retry', async () => {
    const user = userEvent.setup();
    const api = makeApi();
    (api.start as ReturnType<typeof vi.fn>).mockRejectedValueOnce(new Error('x'));
    show(api);

    await user.click(await screen.findByRole('button', { name: 'Continue to secure payment' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('We could not start your payment');
    expect(screen.getByRole('button', { name: 'Continue to secure payment' })).toBeEnabled();
  });

  it('sends a signed-out customer to sign in, from load and from start', async () => {
    const user = userEvent.setup();
    const out = show({ load: vi.fn().mockRejectedValue(new UnauthorizedError()), start: vi.fn() });
    expect(await screen.findByRole('heading', { name: 'Sign in page' })).toBeInTheDocument();
    out.unmount();

    const api = makeApi();
    (api.start as ReturnType<typeof vi.fn>).mockRejectedValueOnce(new UnauthorizedError());
    show(api);
    await user.click(await screen.findByRole('button', { name: 'Continue to secure payment' }));
    expect(await screen.findByRole('heading', { name: 'Sign in page' })).toBeInTheDocument();
  });

  it('shows the error state when options cannot be loaded', async () => {
    show({ load: vi.fn().mockRejectedValue(new Error('x')), start: vi.fn() });

    expect(await screen.findByRole('alert')).toHaveTextContent('We could not load your payment options');
    expect(screen.getByRole('region', { name: 'Payment options: error state' })).toBeInTheDocument();
  });

  it('goes back to the cart when no checkout was reviewed', async () => {
    sessionStorage.clear();
    show(makeApi());

    expect(await screen.findByRole('heading', { name: 'Cart page' })).toBeInTheDocument();
  });

  it('formatDue writes an ISO date without time zone drift', () => {
    expect(formatDue('2027-03-01')).toBe('Mar 1, 2027');
  });

  it('defaultApi loads the options and starts a session with the customer credential', async () => {
    sessionStorage.setItem('spark.session', JSON.stringify({ refreshToken: 'tok' }));
    const fetchMock = vi
      .fn()
      .mockResolvedValueOnce({ status: 200, ok: true, json: async () => options() })
      .mockResolvedValueOnce({ status: 201, ok: true, json: async () => ({ hostedUrl: '/pay/hosted?session=s9' }) })
      .mockResolvedValueOnce({ status: 401, ok: false })
      .mockResolvedValueOnce({ status: 500, ok: false });
    vi.stubGlobal('fetch', fetchMock);

    expect((await defaultPayOptionsApi.load('v 1')).validationId).toBe('v1');
    expect(await defaultPayOptionsApi.start({ validationId: 'v1', payMode: 'FULL', autoRenewOptIn: false })).toBe('/pay/hosted?session=s9');
    await expect(defaultPayOptionsApi.load('v1')).rejects.toBeInstanceOf(UnauthorizedError);
    await expect(defaultPayOptionsApi.start({ validationId: 'v1', payMode: 'FULL', autoRenewOptIn: false })).rejects.toThrow('Could not start payment');

    expect(fetchMock.mock.calls[0][0]).toBe('/api/v1/checkout/payment-options?validationId=v%201');
    expect((fetchMock.mock.calls[0][1] as RequestInit).headers).toMatchObject({ Authorization: 'Bearer tok' });
    expect(JSON.parse((fetchMock.mock.calls[1][1] as RequestInit).body as string)).toEqual({ validationId: 'v1', payMode: 'FULL', autoRenewOptIn: false });
    await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(4));
  });
});
