import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { UnauthorizedError } from './Profile';
import { Checkout, defaultCheckoutApi, type CheckoutApi, type CheckoutSummaryData, type ValidateResult } from './Checkout';

const money = (minor: number) => ({ amount: minor / 100, minor, currency: 'USD' });

function summary(over: Partial<CheckoutSummaryData> = {}): CheckoutSummaryData {
  return {
    validationId: 'v1',
    lines: [
      {
        lineId: 'l1', packageName: 'Christmas Classic Evergreen', serviceDate: '2026-12-14', price: money(148000),
        description: 'Christmas Classic Evergreen, Christmas 2026, interior + exterior, Signature, 4 rooms, Maple Street house',
        items: [
          { kind: 'INTERIOR', label: 'Interior', qty: 4, amount: money(90000) },
          { kind: 'EXTRA_ROOMS', label: 'Extra rooms', qty: 1, amount: money(10000) },
          { kind: 'EXTERIOR', label: 'Exterior', qty: null, amount: money(43000) },
          { kind: 'ADD_ON', label: 'Extra wreath', qty: 2, amount: money(5000) },
        ],
      },
    ],
    subtotal: money(148000),
    discounts: [{ ruleId: 'r1', name: 'First booking', percent: 10, savings: money(10000), capApplied: false }],
    discountTotal: money(10000), capApplied: false, capPct: 25,
    points: { applied: 0, value: money(0), balance: 1240 },
    fees: money(0),
    tax: { amount: money(17655), rate: 8.25, jurisdiction: 'TX', label: 'Sales tax (tax service, TX 8.25%)' },
    totalDue: money(155655),
    schedule: { required: false, accepted: false, renewalTerms: 'Renewal is opt-in.', installments: [] },
    ...over,
  };
}

const multi = summary({
  schedule: {
    required: true, accepted: false, renewalTerms: 'Renewal is opt-in: nothing renews automatically.',
    installments: [
      { label: 'Christmas 2026', season: 'Christmas', year: 2026, amount: money(100000) },
      { label: 'Spring 2027', season: 'Spring', year: 2027, amount: money(55655) },
    ],
  },
});

function api(first: ValidateResult | (() => Promise<ValidateResult>) = { kind: 'ok', summary: summary() }): CheckoutApi {
  return { validate: vi.fn(typeof first === 'function' ? first : () => Promise.resolve(first)) };
}

function setup(a: CheckoutApi) {
  render(
    <MemoryRouter initialEntries={['/checkout']}>
      <Routes>
        <Route path="/checkout" element={<Checkout api={a} />} />
        <Route path="/signin" element={<h1>Sign in page</h1>} />
        <Route path="/cart" element={<h1>Cart page</h1>} />
        <Route path="/payment-options" element={<h1>Payment options page</h1>} />
      </Routes>
    </MemoryRouter>,
  );
}

beforeEach(() => sessionStorage.setItem('spark.session', JSON.stringify({ accessToken: 'a', refreshToken: 'r-token' })));
afterEach(() => {
  sessionStorage.clear();
  vi.unstubAllGlobals();
});

describe('Checkout', () => {
  it('shows loading, then the validated order with an itemized summary (AC-064, AC-065)', async () => {
    setup(api());

    expect(screen.getByRole('region', { name: 'Checkout: loading state' })).toHaveTextContent('Loading checkout validation...');
    expect(await screen.findByRole('heading', { name: 'Review your order' })).toBeInTheDocument();
    expect(screen.getByRole('status')).toHaveTextContent('Availability, dates, prices, promotions and sales tax were checked just now.');
    const charges = screen.getByRole('list', { name: 'Charges for Christmas Classic Evergreen' });
    expect(charges).toHaveTextContent('Interior: $900.00');
    expect(charges).toHaveTextContent('Extra rooms x1: $100.00');
    expect(charges).toHaveTextContent('Exterior: $430.00');
    expect(charges).toHaveTextContent('Extra wreath x2: $50.00');
    expect(screen.getByText(/Dec 14/)).toBeInTheDocument();
    const sum = screen.getByRole('complementary', { name: 'Order summary' });
    expect(sum).toHaveTextContent('Subtotal (1 line)$1,480.00');
    expect(sum).toHaveTextContent('First booking-$100.00');
    expect(sum).toHaveTextContent('Points applied$0.00');
    expect(sum).toHaveTextContent('Fees$0.00');
    expect(sum).toHaveTextContent('Sales tax (tax service, TX 8.25%)$176.55');
    expect(sum).toHaveTextContent('Total due (USD)$1,556.55');
  });

  it('AC-065: shows a "cap applied" note when the discount cap binds', async () => {
    setup(api({ kind: 'ok', summary: summary({ capApplied: true, discounts: [{ ruleId: 'r1', name: 'Multi-season', percent: 20, savings: money(37000), capApplied: true }] }) }));

    const sum = await screen.findByRole('complementary', { name: 'Order summary' });

    expect(sum).toHaveTextContent('Multi-season (cap applied)');
    expect(sum).toHaveTextContent('Discount cap applied: discounts are limited to 25% of the subtotal.');
  });

  it('AC-064: sends the previously seen validation and shows what changed before payment', async () => {
    sessionStorage.setItem('spark.checkoutValidationId', 'old');
    const changed = summary({ validationId: 'v2', totalDue: money(272810) });
    const a = api({ kind: 'changed', summary: changed, message: 'The Christmas 2026 date moved from Dec 14 to Dec 15.', changes: [{ kind: 'DATE', message: 'Date changed from Dec 14 to Dec 15.' }, { kind: 'TAX', message: 'Sales tax changed from $176.55 to $208.10.' }] });
    setup(a);

    expect(await screen.findByText('Something changed.')).toBeInTheDocument();
    expect(a.validate).toHaveBeenCalledWith({ previousValidationId: 'old', pointsToApply: 0 });
    expect(screen.getByRole('heading', { name: 'Changes' }).closest('div')).toHaveTextContent('Sales tax changed from $176.55 to $208.10.');
    expect(screen.queryByRole('button', { name: 'Continue to payment option' })).not.toBeInTheDocument();
    expect(sessionStorage.getItem('spark.checkoutValidationId')).toBe('old');

    await userEvent.click(screen.getByRole('button', { name: 'Accept and continue' }));

    expect(sessionStorage.getItem('spark.checkoutValidationId')).toBe('v2');
    expect(await screen.findByRole('button', { name: 'Continue to payment option' })).toBeEnabled();
  });

  it('AC-066: a multi-season plan shows the schedule and renewal terms and blocks payment until accepted', async () => {
    setup(api({ kind: 'ok', summary: multi }));

    const group = await screen.findByRole('group', { name: 'Payment schedule and renewal terms' });
    expect(group).toHaveTextContent('Christmas 2026: $1,000.00');
    expect(group).toHaveTextContent('Spring 2027: $556.55');
    expect(group).toHaveTextContent('Renewal is opt-in: nothing renews automatically.');
    const go = screen.getByRole('button', { name: 'Continue to payment option' });
    expect(go).toBeDisabled();
    expect(screen.getByText('Accept the payment schedule and renewal terms to continue.')).toBeInTheDocument();

    await userEvent.click(screen.getByRole('checkbox', { name: 'I accept the payment schedule and renewal terms' }));
    expect(go).toBeEnabled();
    await userEvent.click(go);

    expect(await screen.findByRole('heading', { name: 'Payment options page' })).toBeInTheDocument();
  });

  it('a single-season order has no schedule section', async () => {
    setup(api());

    await screen.findByRole('heading', { name: 'Review your order' });

    expect(screen.queryByRole('group', { name: 'Payment schedule and renewal terms' })).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Continue to payment option' })).toBeEnabled();
  });

  it('AC-067: when the tax service is down it blocks checkout, never shows a tax figure and offers Retry', async () => {
    const validate = vi.fn<CheckoutApi['validate']>()
      .mockResolvedValueOnce({ kind: 'taxerror', message: 'x' })
      .mockResolvedValueOnce({ kind: 'ok', summary: summary() });
    setup({ validate });

    expect(await screen.findByRole('alert')).toHaveTextContent('We cannot calculate sales tax right now. Checkout is paused. We never guess tax.');
    expect(screen.queryByRole('button', { name: /Continue to payment option/ })).not.toBeInTheDocument();
    expect(screen.queryByText(/Total due/)).not.toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Back to cart' })).toHaveAttribute('href', '/cart');

    await userEvent.click(screen.getByRole('button', { name: 'Retry' }));

    expect(await screen.findByText('Total due (USD)')).toBeInTheDocument();
    expect(validate).toHaveBeenCalledTimes(2);
  });

  it('shows why checkout is paused when the cart cannot be checked out', async () => {
    setup(api({ kind: 'blocked', code: 'CART_HAS_UNAVAILABLE_LINES', message: 'Some packages are no longer available.' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('Some packages are no longer available.');
    expect(screen.getByRole('link', { name: 'Back to cart' })).toBeInTheDocument();
  });

  it('applying points revalidates with the points and shows the reduction', async () => {
    const withPoints = summary({ points: { applied: 500, value: money(2500), balance: 1240 }, totalDue: money(153155) });
    const validate = vi.fn<CheckoutApi['validate']>().mockResolvedValueOnce({ kind: 'ok', summary: summary() }).mockResolvedValueOnce({ kind: 'ok', summary: withPoints });
    setup({ validate });
    await screen.findByRole('heading', { name: 'Review your order' });

    await userEvent.click(screen.getByRole('checkbox', { name: 'Apply 500 points (-$25.00)' }));

    await waitFor(() => expect(screen.getByRole('complementary', { name: 'Order summary' })).toHaveTextContent('Points applied-$25.00'));
    expect(validate).toHaveBeenLastCalledWith({ previousValidationId: 'v1', pointsToApply: 500 });
  });

  it('shows an error with a retry when validation fails unexpectedly', async () => {
    const validate = vi.fn<CheckoutApi['validate']>().mockRejectedValueOnce(new Error('boom')).mockResolvedValueOnce({ kind: 'ok', summary: summary() });
    setup({ validate });

    expect(await screen.findByRole('alert')).toHaveTextContent('We could not validate your order.');

    await userEvent.click(screen.getByRole('button', { name: 'Try again' }));

    expect(await screen.findByText('Total due (USD)')).toBeInTheDocument();
  });

  it('sends a signed-out customer to sign in', async () => {
    setup({ validate: vi.fn(() => Promise.reject(new UnauthorizedError())) });

    expect(await screen.findByRole('heading', { name: 'Sign in page' })).toBeInTheDocument();
  });
});

describe('defaultCheckoutApi', () => {
  const respond = (status: number, body: unknown) => vi.stubGlobal('fetch', vi.fn(() => Promise.resolve(new Response(JSON.stringify(body), { status }))));

  it('posts to /checkout/validate with the session and maps 200, 409, 503 and 422', async () => {
    respond(200, summary());
    expect((await defaultCheckoutApi.validate({ previousValidationId: 'p', pointsToApply: 0 })).kind).toBe('ok');
    const [url, init] = (fetch as unknown as ReturnType<typeof vi.fn>).mock.calls[0] as [string, RequestInit];
    expect(url).toBe('/api/v1/checkout/validate');
    expect(init.method).toBe('POST');
    expect(JSON.parse(String(init.body))).toEqual({ previousValidationId: 'p', pointsToApply: 0 });
    expect((init.headers as Record<string, string>).Authorization).toBe('Bearer r-token');

    respond(409, { code: 'PRICE_CHANGED', message: 'm', changes: [{ kind: 'TAX', message: 'c' }], quote: summary() });
    expect(await defaultCheckoutApi.validate({ previousValidationId: null, pointsToApply: 0 })).toMatchObject({ kind: 'changed', changes: [{ kind: 'TAX' }] });

    respond(503, { code: 'TAX_UNAVAILABLE', message: 'retry' });
    expect(await defaultCheckoutApi.validate({ previousValidationId: null, pointsToApply: 0 })).toMatchObject({ kind: 'taxerror' });

    respond(422, { code: 'CART_EMPTY', message: 'Your cart is empty.' });
    expect(await defaultCheckoutApi.validate({ previousValidationId: null, pointsToApply: 0 })).toMatchObject({ kind: 'blocked', code: 'CART_EMPTY' });
  });

  it('throws UnauthorizedError on 401 and an Error on other failures', async () => {
    respond(401, {});
    await expect(defaultCheckoutApi.validate({ previousValidationId: null, pointsToApply: 0 })).rejects.toBeInstanceOf(UnauthorizedError);
    respond(500, {});
    await expect(defaultCheckoutApi.validate({ previousValidationId: null, pointsToApply: 0 })).rejects.toThrow('Could not validate checkout');
  });
});
