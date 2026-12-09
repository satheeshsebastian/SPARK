import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { UnauthorizedError } from './Profile';
import { PricingSummary, defaultPricingSummaryApi, type PricingSummaryApi, type PricingSummaryData } from './PricingSummary';

const money = (minor: number) => ({ amount: minor / 100, minor, currency: 'USD' });

function summary(over: Partial<PricingSummaryData> = {}): PricingSummaryData {
  return {
    quoteId: 'q_1',
    lines: [
      {
        lineId: 'L1', package: 'Fall Cozy Home', tier: 'SIGNATURE',
        parts: [
          { kind: 'INTERIOR', base: money(56000), includedRooms: 3, extraRooms: 1, extraRoomsTotal: money(13000), total: money(69000) },
          { kind: 'EXTERIOR', base: money(43000), total: money(43000) },
        ],
        addOns: [{ addOnId: 'a1', name: 'Extra wreath', qty: 1, unitPrice: money(4500), total: money(4500) }],
        subtotal: money(116500),
      },
    ],
    subtotal: money(119000),
    discounts: [
      { ruleId: 'r1', name: 'Multi-season discount', type: 'MULTI_SEASON', percent: 10, savings: money(11900), appliedTo: ['L1'] },
      { ruleId: 'r2', name: 'First-time welcome', type: 'FIRST_TIME', percent: 5, savings: money(5950), appliedTo: ['L1'] },
    ],
    discountTotal: money(17850),
    cap: { maxDiscountPct: 30, amount: money(35700) },
    capApplied: false,
    totalDue: money(101150),
    ...over,
  };
}

function api(over: Partial<PricingSummaryApi> = {}): PricingSummaryApi {
  return { load: vi.fn(() => Promise.resolve({ status: 'ok' as const, summary: summary() })), ...over };
}

function setup(a: PricingSummaryApi) {
  render(
    <MemoryRouter initialEntries={['/pricing-summary/q_1']}>
      <Routes>
        <Route path="/pricing-summary/:quoteId" element={<PricingSummary api={a} />} />
        <Route path="/signin" element={<h1>Sign in page</h1>} />
        <Route path="/plan-builder" element={<h1>Plan builder page</h1>} />
        <Route path="/cart" element={<h1>Cart page</h1>} />
      </Routes>
    </MemoryRouter>,
  );
}

beforeEach(() => sessionStorage.setItem('spark.session', JSON.stringify({ accessToken: 'a', refreshToken: 'r-token' })));
afterEach(() => {
  sessionStorage.clear();
  vi.unstubAllGlobals();
});

describe('PricingSummary', () => {
  it('shows loading, then every applied discount by name with its savings (AC-046)', async () => {
    setup(api());

    expect(screen.getByRole('region', { name: 'Price summary: loading state' })).toHaveTextContent('Loading your price...');
    expect(await screen.findByRole('heading', { name: 'Price summary' })).toBeInTheDocument();
    expect(screen.getByRole('rowheader', { name: 'Interior, Signature (3 rooms included)' })).toBeInTheDocument();
    expect(screen.getByRole('rowheader', { name: 'Extra room (1 x $130.00)' })).toBeInTheDocument();
    expect(screen.getByRole('rowheader', { name: 'Add-ons: Extra wreath' })).toBeInTheDocument();
    const totals = screen.getByRole('region', { name: 'Price totals' });
    const multi = within(totals).getByRole('rowheader', { name: 'Multi-season discount (10%)' }).closest('tr') as HTMLElement;
    expect(multi).toHaveTextContent('-$119.00');
    expect(within(totals).getByRole('rowheader', { name: 'First-time welcome (5%)' }).closest('tr')).toHaveTextContent('-$59.50');
    expect(within(totals).getByRole('rowheader', { name: 'Total' }).closest('tr')).toHaveTextContent('$1,011.50');
  });

  it('AC-047: states the discounts are within the cap when the cap is not reached', async () => {
    setup(api());

    expect(await screen.findByText('Discounts total 15%: within the 30% cap')).toBeInTheDocument();
    expect(screen.queryByText(/Cap applied/)).not.toBeInTheDocument();
  });

  it('AC-049: flags the cap and shows each discount at its actual savings', async () => {
    const capped = summary({
      discounts: [
        { ruleId: 'r1', name: 'Multi-season discount', type: 'MULTI_SEASON', percent: 25, savings: money(29750), appliedTo: ['L1'] },
        { ruleId: 'r2', name: 'First-time welcome', type: 'FIRST_TIME', percent: 10, savings: money(5950), appliedTo: ['L1'] },
      ],
      discountTotal: money(35700), capApplied: true, totalDue: money(83300),
    });
    setup(api({ load: vi.fn(() => Promise.resolve({ status: 'ok' as const, summary: capped })) }));

    expect(await screen.findByText('Cap applied: discounts are limited to 30% of the subtotal')).toBeInTheDocument();
    expect(screen.getByRole('rowheader', { name: 'First-time welcome (10%)' }).closest('tr')).toHaveTextContent('-$59.50');
    expect(screen.getByRole('rowheader', { name: 'Total' }).closest('tr')).toHaveTextContent('$833.00');
  });

  it('shows no discount rows when none are eligible', async () => {
    setup(api({ load: vi.fn(() => Promise.resolve({ status: 'ok' as const, summary: summary({ discounts: [], discountTotal: money(0), totalDue: money(119000) }) })) }));

    expect(await screen.findByText('Discounts total 0%: within the 30% cap')).toBeInTheDocument();
    expect(screen.getByRole('rowheader', { name: 'Total' }).closest('tr')).toHaveTextContent('$1,190.00');
  });

  it('shows the error state with the server message and a way back when the price changed', async () => {
    setup(api({ load: vi.fn(() => Promise.resolve({ status: 'rejected' as const, message: 'This quote expired. Review your selection to get a new price.' })) }));

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Something went wrong.');
    expect(alert).toHaveTextContent('This quote expired.');
    await userEvent.click(screen.getByRole('link', { name: 'Review package' }));
    expect(await screen.findByRole('heading', { name: 'Plan builder page' })).toBeInTheDocument();
  });

  it('retries after a failed load', async () => {
    const load = vi.fn()
      .mockRejectedValueOnce(new Error('boom'))
      .mockResolvedValueOnce({ status: 'ok', summary: summary() });
    setup({ load });

    await userEvent.click(await screen.findByRole('button', { name: 'Try again' }));

    expect(await screen.findByRole('heading', { name: 'Price summary' })).toBeInTheDocument();
    expect(load).toHaveBeenCalledTimes(2);
  });

  it('sends a signed-out customer to sign in', async () => {
    setup(api({ load: vi.fn(() => Promise.reject(new UnauthorizedError())) }));

    expect(await screen.findByRole('heading', { name: 'Sign in page' })).toBeInTheDocument();
  });

  it('offers the next steps to cart and checkout', async () => {
    setup(api());

    await screen.findByRole('heading', { name: 'Price summary' });
    expect(screen.getByRole('link', { name: 'Go straight to checkout' })).toHaveAttribute('href', '/checkout');
    await userEvent.click(screen.getByRole('link', { name: 'Add to cart' }));
    expect(await screen.findByRole('heading', { name: 'Cart page' })).toBeInTheDocument();
  });

  it('default api posts the quote id and plan with the session credential and maps statuses', async () => {
    sessionStorage.setItem('spark.planId', 'plan-1');
    const fetchMock = vi.fn()
      .mockResolvedValueOnce(new Response(JSON.stringify(summary()), { status: 200 }))
      .mockResolvedValueOnce(new Response(JSON.stringify({ message: 'We could not find that quote.' }), { status: 404 }))
      .mockResolvedValueOnce(new Response('{}', { status: 401 }))
      .mockResolvedValueOnce(new Response('{}', { status: 500 }));
    vi.stubGlobal('fetch', fetchMock);

    const ok = await defaultPricingSummaryApi.load('q_1');
    expect(ok.status).toBe('ok');
    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit];
    expect(url).toBe('/api/v1/pricing/summary');
    expect(JSON.parse(init.body as string)).toEqual({ quoteId: 'q_1', planId: 'plan-1' });
    expect((init.headers as Record<string, string>).Authorization).toBe('Bearer r-token');
    expect(await defaultPricingSummaryApi.load('q_x')).toEqual({ status: 'rejected', message: 'We could not find that quote.' });
    await expect(defaultPricingSummaryApi.load('q_1')).rejects.toBeInstanceOf(UnauthorizedError);
    await expect(defaultPricingSummaryApi.load('q_1')).rejects.toThrow('Could not load');
  });
});
