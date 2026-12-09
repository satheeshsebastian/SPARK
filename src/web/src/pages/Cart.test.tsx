import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { UnauthorizedError } from './Profile';
import { Cart, defaultCartApi, describeLine, type CartApi, type CartData, type CartLineData } from './Cart';

const money = (minor: number) => ({ amount: minor / 100, minor, currency: 'USD' });

function line(over: Partial<CartLineData> = {}): CartLineData {
  return {
    id: 'l1', packageId: 'p1', packageName: 'Fall Cozy Home', season: 'Fall', year: 2026, scope: 'BOTH', parts: ['INTERIOR', 'EXTERIOR'],
    tierId: 't1', tier: 'SIGNATURE', rooms: 4,
    roomTypes: [{ id: 'r1', name: 'Living room' }, { id: 'r2', name: 'Dining room' }, { id: 'r1', name: 'Living room' }, { id: 'r3', name: 'Bedroom' }],
    areas: [{ id: 'a1', name: 'Porch' }], addOns: [{ addOnId: 'x1', name: 'Extra wreath', qty: 2 }],
    homeId: 'h1', homeLabel: 'Maple Lane', recipientName: null, price: money(119000), available: true, unavailable: null,
    ...over,
  };
}

const gift = line({
  id: 'l3', packageName: 'Spring Blossom Welcome', season: 'Spring', year: 2027, scope: 'INTERIOR', parts: ['INTERIOR'], tier: 'PREMIUM', rooms: 3,
  roomTypes: [{ id: 'r1', name: 'Living room' }], areas: [], addOns: [], homeId: null, homeLabel: null, recipientName: 'Jordan Lee', price: money(74000),
});

function cart(over: Partial<CartData> = {}): CartData {
  return {
    groupBy: 'home',
    groups: [
      { key: 'home:h1', kind: 'HOME', label: 'For: Maple Lane', subtotal: money(119000), lines: [line()] },
      { key: 'recipient:jordan lee', kind: 'RECIPIENT', label: 'Gift for: Jordan Lee', subtotal: money(74000), lines: [gift] },
    ],
    lineCount: 2, unavailableCount: 0, subtotal: money(193000),
    discounts: [{ ruleId: 'r1', name: 'Multi-season discount', percent: 10, savings: money(19300) }],
    discountTotal: money(19300), capApplied: false, totalDue: money(173700),
    ...over,
  };
}

function api(over: Partial<CartApi> = {}): CartApi {
  return {
    load: vi.fn(() => Promise.resolve(cart())),
    remove: vi.fn(() => Promise.resolve(cart({ groups: [], lineCount: 0 }))),
    ...over,
  };
}

function setup(a: CartApi) {
  render(
    <MemoryRouter initialEntries={['/cart']}>
      <Routes>
        <Route path="/cart" element={<Cart api={a} />} />
        <Route path="/signin" element={<h1>Sign in page</h1>} />
        <Route path="/packages" element={<h1>Packages page</h1>} />
        <Route path="/checkout" element={<h1>Checkout page</h1>} />
        <Route path="/plan-builder/:lineId/configure" element={<h1>Configure page</h1>} />
      </Routes>
    </MemoryRouter>,
  );
}

beforeEach(() => sessionStorage.setItem('spark.session', JSON.stringify({ accessToken: 'a', refreshToken: 'r-token' })));
afterEach(() => {
  sessionStorage.clear();
  vi.unstubAllGlobals();
});

describe('Cart', () => {
  it('shows loading, then lines grouped by home with group subtotals and the order summary (AC-057, AC-058)', async () => {
    setup(api());

    expect(screen.getByRole('region', { name: 'Cart: loading state' })).toHaveTextContent('Loading your cart...');
    expect(await screen.findByRole('heading', { name: 'Cart' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'For: Maple Lane' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Gift for: Jordan Lee' })).toBeInTheDocument();
    const maple = screen.getByRole('region', { name: 'Lines for For: Maple Lane' });
    expect(within(maple).getByRole('rowheader', { name: 'Subtotal' }).closest('tr')).toHaveTextContent('$1,190.00');
    const summary = screen.getByRole('complementary', { name: 'Order summary' });
    expect(summary).toHaveTextContent('$1,930.00');
    expect(summary).toHaveTextContent('Multi-season discount');
    expect(summary).toHaveTextContent('-$193.00');
    expect(summary).toHaveTextContent('$1,737.00');
  });

  it('AC-058: switching the grouping asks the server for the other grouping', async () => {
    const recipientCart = cart({
      groupBy: 'recipient',
      groups: [
        { key: 'self', kind: 'SELF', label: 'For: me', subtotal: money(119000), lines: [line()] },
        { key: 'recipient:jordan lee', kind: 'RECIPIENT', label: 'Gift for: Jordan Lee', subtotal: money(74000), lines: [gift] },
      ],
    });
    const load = vi.fn((g: string) => Promise.resolve(g === 'home' ? cart() : recipientCart));
    setup(api({ load }));
    await screen.findByRole('heading', { name: 'For: Maple Lane' });
    expect(screen.getByRole('button', { name: 'By home' })).toHaveAttribute('aria-pressed', 'true');

    await userEvent.click(screen.getByRole('button', { name: 'By recipient' }));

    expect(await screen.findByRole('heading', { name: 'For: me' })).toBeInTheDocument();
    expect(load).toHaveBeenLastCalledWith('recipient');
    expect(screen.getByRole('button', { name: 'By recipient' })).toHaveAttribute('aria-pressed', 'true');
  });

  it('AC-060: a line shows package, season and year, parts, tier, rooms and types, areas and add-ons', async () => {
    setup(api());

    expect(await screen.findByRole('rowheader', {
      name: 'Fall Cozy Home, Fall 2026, interior + exterior, 4 rooms (Living room, Dining room, Bedroom), areas: Porch, add-ons: Extra wreath x2',
    })).toBeInTheDocument();
    expect(screen.getByRole('rowheader', { name: 'Spring Blossom Welcome, Spring 2027, interior only, 3 rooms (Living room)' })).toBeInTheDocument();
    expect(screen.getByRole('cell', { name: 'Signature' })).toBeInTheDocument();
    expect(describeLine(line({ scope: 'EXTERIOR', rooms: null, roomTypes: [], addOns: [] }))).toBe('Fall Cozy Home, Fall 2026, exterior only, areas: Porch');
  });

  it('AC-060: Edit hands the line values to the configurator and opens it', async () => {
    setup(api());
    const edit = (await screen.findAllByRole('link', { name: 'Edit' }))[0];

    await userEvent.click(edit);

    expect(await screen.findByRole('heading', { name: 'Configure page' })).toBeInTheDocument();
    const saved = JSON.parse(sessionStorage.getItem('spark.cartEdit') ?? '{}') as Record<string, unknown>;
    expect(saved).toMatchObject({ lineId: 'l1', packageId: 'p1', scope: 'BOTH', tierId: 't1', rooms: 4, homeId: 'h1', areaIds: ['a1'] });
    expect(saved.roomTypeIds).toEqual(['r1', 'r2', 'r1', 'r3']);
    expect(saved.addOns).toEqual([{ addOnId: 'x1', qty: 2 }]);
  });

  it('AC-059: removing a line shows the totals the server returns straight away', async () => {
    const after = cart({
      groups: [{ key: 'home:h1', kind: 'HOME', label: 'For: Maple Lane', subtotal: money(119000), lines: [line()] }],
      lineCount: 1, subtotal: money(119000), discounts: [], discountTotal: money(0), totalDue: money(119000),
    });
    const remove = vi.fn(() => Promise.resolve(after));
    setup(api({ remove }));
    await screen.findByRole('heading', { name: 'For: Maple Lane' });

    await userEvent.click(screen.getByRole('button', { name: 'Remove Spring Blossom Welcome' }));

    expect(remove).toHaveBeenCalledWith('l3', 'home');
    await waitFor(() => expect(screen.queryByRole('heading', { name: 'Gift for: Jordan Lee' })).not.toBeInTheDocument());
    expect(screen.getByRole('complementary', { name: 'Order summary' })).toHaveTextContent('$1,190.00');
    expect(screen.queryByText('Multi-season discount')).not.toBeInTheDocument();
    expect(screen.getByRole('status')).toHaveTextContent('Spring Blossom Welcome was removed from your cart.');
  });

  it('AC-061: an unavailable line is marked, excluded, and checkout is blocked until it is removed or replaced', async () => {
    const gone = line({
      id: 'l2', packageName: 'Christmas Classic Evergreen', season: 'Christmas', scope: 'EXTERIOR', rooms: null, roomTypes: [], areas: [], addOns: [],
      price: money(0), available: false,
      unavailable: { code: 'PACKAGE_NOT_AVAILABLE', message: 'This package is no longer available.', replacementHint: 'Remove this line or replace it with another Christmas package.' },
    });
    setup(api({ load: vi.fn(() => Promise.resolve(cart({
      groups: [{ key: 'home:h1', kind: 'HOME', label: 'For: Maple Lane', subtotal: money(119000), lines: [line(), gone] }],
      lineCount: 2, unavailableCount: 1, subtotal: money(119000), discounts: [], discountTotal: money(0), totalDue: money(119000),
    }))) }));

    const alerts = await screen.findAllByRole('alert');
    expect(alerts.some((a) => a.textContent?.includes('One package is no longer available.'))).toBe(true);
    expect(screen.getByText(/Remove this line or replace it with another Christmas package\./)).toBeInTheDocument();
    expect(screen.getByText('Not included')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Replace' })).toHaveAttribute('href', '/packages');
    expect(screen.getByRole('button', { name: 'Check out' })).toBeDisabled();
    expect(screen.queryByRole('link', { name: 'Check out' })).not.toBeInTheDocument();
    expect(screen.getByRole('complementary', { name: 'Order summary' })).toHaveTextContent('$1,190.00');
  });

  it('links to checkout when every line is available', async () => {
    setup(api());

    expect(await screen.findByRole('link', { name: 'Check out' })).toHaveAttribute('href', '/checkout');
  });

  it('shows the empty state with a link to the packages', async () => {
    setup(api({ load: vi.fn(() => Promise.resolve(cart({ groups: [], lineCount: 0 }))) }));

    expect(await screen.findByRole('heading', { name: 'Your cart is empty' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Browse packages' })).toHaveAttribute('href', '/packages');
  });

  it('shows the error state and retries', async () => {
    const load = vi.fn().mockRejectedValueOnce(new Error('boom')).mockResolvedValueOnce(cart());
    setup(api({ load }));

    expect(await screen.findByRole('alert')).toHaveTextContent('We could not load your cart. Try again.');
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }));

    expect(await screen.findByRole('heading', { name: 'For: Maple Lane' })).toBeInTheDocument();
    expect(load).toHaveBeenCalledTimes(2);
  });

  it('sends a signed-out customer to sign in', async () => {
    setup(api({ load: vi.fn(() => Promise.reject(new UnauthorizedError())) }));

    expect(await screen.findByRole('heading', { name: 'Sign in page' })).toBeInTheDocument();
  });

  it('default api reads and deletes with the session credential', async () => {
    const fetchMock = vi.fn(() => Promise.resolve(new Response(JSON.stringify(cart()), { status: 200 })));
    vi.stubGlobal('fetch', fetchMock);

    await defaultCartApi.load('recipient');
    await defaultCartApi.remove('l1', 'home');

    const calls = fetchMock.mock.calls as unknown as [string, RequestInit][];
    expect(calls[0][0]).toBe('/api/v1/me/cart?groupBy=recipient');
    expect(calls[1][0]).toBe('/api/v1/me/cart/lines/l1?groupBy=home');
    expect(calls[1][1].method).toBe('DELETE');
    expect((calls[0][1].headers as Record<string, string>).Authorization).toBe('Bearer r-token');
  });

  it('default api maps 401 to UnauthorizedError and other failures to errors', async () => {
    vi.stubGlobal('fetch', vi.fn(() => Promise.resolve(new Response('{}', { status: 401 }))));
    await expect(defaultCartApi.load('home')).rejects.toBeInstanceOf(UnauthorizedError);
    vi.stubGlobal('fetch', vi.fn(() => Promise.resolve(new Response('{}', { status: 500 }))));
    await expect(defaultCartApi.remove('l1', 'home')).rejects.toThrow('Could not remove the line');
  });
});
