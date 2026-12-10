import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { AssistantCart, defaultAssistantCartApi, type AssistantCartApi, type AssistantCartSummary } from './AssistantCart';
import { UnauthorizedError } from './Profile';

const suggestion = {
  packageId: 'p1', packageName: 'Fall Cozy Home', collection: 'Fall', scope: 'BOTH' as const, tier: 'SIGNATURE', rooms: 3, addOns: [{ addOnId: 'a1', name: 'Wreath', qty: 2 }],
  price: { amount: 990, minor: 99000, currency: 'USD' }, includes: ['Interior: living room, dining room, bedroom', 'Exterior: entryway, porch'],
};
const summary = (over: Partial<AssistantCartSummary> = {}): AssistantCartSummary => ({
  suggestion, inCart: false, lineId: null, checkoutPath: '/checkout', orderPlaced: false, ...over,
});
const reply = (over = {}) => ({ text: 'ok', suggestion: null, cartChanged: false, lineId: null, checkoutPath: null, ...over });

function api(over: Partial<AssistantCartApi> = {}): AssistantCartApi {
  return { cart: vi.fn(() => Promise.resolve(summary())), send: vi.fn(() => Promise.resolve(reply({ suggestion }))), ...over };
}

function setup(a: AssistantCartApi, url = '/assistant/cart?session=s1') {
  render(
    <MemoryRouter initialEntries={[url]}>
      <Routes>
        <Route path="/assistant/cart" element={<AssistantCart api={a} />} />
        <Route path="/signin" element={<h1>Sign in page</h1>} />
      </Routes>
    </MemoryRouter>,
  );
}

beforeEach(() => sessionStorage.setItem('spark.session', JSON.stringify({ accessToken: 'a', refreshToken: 'r-token' })));
afterEach(() => {
  sessionStorage.clear();
  vi.unstubAllGlobals();
});

describe('AssistantCart page (SCR-033)', () => {
  it('shows loading, then the priced suggestion with the rules applied', async () => {
    setup(api());

    expect(screen.getByRole('region', { name: 'Assistant suggestion: loading state' })).toBeInTheDocument();
    expect(await screen.findByRole('heading', { name: 'Fall Cozy Home: interior + exterior, Signature' })).toBeInTheDocument();
    expect(screen.getByText(/Priced by the same engine as the site: \$990\.00 with 3 rooms\. Add-ons: Wreath x2\./)).toBeInTheDocument();
    expect(screen.getByText('Exterior: entryway, porch')).toBeInTheDocument();
    expect(screen.getByText('Payment only on checkout')).toBeInTheDocument();
    expect(screen.getByRole('region', { name: 'Assistant suggestion: default state' })).toBeInTheDocument();
  });

  it('AC-083: after adding, offers the normal secure checkout and never an order button', async () => {
    const a = api({ cart: vi.fn().mockResolvedValueOnce(summary()).mockResolvedValue(summary({ inCart: true, lineId: 'l1' })), send: vi.fn(() => Promise.resolve(reply({ cartChanged: true, lineId: 'l1', checkoutPath: '/checkout' }))) });
    setup(a);

    await userEvent.click(await screen.findByRole('button', { name: 'Add to cart' }));

    expect(a.send).toHaveBeenCalledWith('s1', 'Add it to my cart');
    expect(await screen.findByRole('status')).toHaveTextContent('Payment happens only on the secure checkout page');
    expect(screen.getByRole('link', { name: 'Go to secure checkout' })).toHaveAttribute('href', '/checkout');
    expect(screen.getByRole('link', { name: 'View your cart' })).toHaveAttribute('href', '/cart');
    expect(screen.queryByRole('button', { name: /place order|pay/i })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Add to cart' })).not.toBeInTheDocument();
  });

  it('sends the quick edits through the assistant', async () => {
    const a = api();
    setup(a);

    await userEvent.click(await screen.findByRole('button', { name: 'Change to Premium' }));
    await userEvent.click(screen.getByRole('button', { name: 'Exterior only' }));

    expect(a.send).toHaveBeenNthCalledWith(1, 's1', 'Make it Premium');
    expect(a.send).toHaveBeenNthCalledWith(2, 's1', 'Make it exterior only');
  });

  it('error state: shows the refusal text and keeps the selection', async () => {
    const refusal = 'That edit is not allowed: interior cannot go below 3 rooms. I kept your original selection.';
    setup(api({ send: vi.fn(() => Promise.resolve(reply({ text: refusal }))) }));

    await userEvent.click(await screen.findByRole('button', { name: 'Exterior only' }));

    expect(await screen.findByRole('alert')).toHaveTextContent(refusal);
    expect(screen.getByRole('region', { name: 'Assistant suggestion: error state' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: /Fall Cozy Home/ })).toBeInTheDocument();
  });

  it('shows a plain message when the edit call fails', async () => {
    setup(api({ send: vi.fn(() => Promise.reject(new Error('down'))) }));

    await userEvent.click(await screen.findByRole('button', { name: 'Exterior only' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('Your selection was kept');
  });

  it('shows the empty selection with a link back to the assistant', async () => {
    setup(api({ cart: vi.fn(() => Promise.resolve(summary({ suggestion: null }))) }));

    expect(await screen.findByRole('heading', { name: 'Nothing selected yet' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Back to the assistant' })).toHaveAttribute('href', '/assistant');
  });

  it('asks to open the assistant first when there is no session', () => {
    setup(api(), '/assistant/cart');

    expect(screen.getByRole('heading', { name: 'No suggestion yet' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Open the assistant' })).toHaveAttribute('href', '/assistant');
  });

  it('shows the load error and retries', async () => {
    const cart = vi.fn<AssistantCartApi['cart']>().mockRejectedValueOnce(new Error('x')).mockResolvedValueOnce(summary());
    setup(api({ cart }));

    expect(await screen.findByRole('alert')).toHaveTextContent('We could not load the suggestion');
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }));

    expect(await screen.findByRole('heading', { name: /Fall Cozy Home/ })).toBeInTheDocument();
  });

  it('sends a signed-out customer to sign in', async () => {
    setup(api({ cart: vi.fn(() => Promise.reject(new UnauthorizedError())) }));

    expect(await screen.findByRole('heading', { name: 'Sign in page' })).toBeInTheDocument();
  });

  it('defaultAssistantCartApi reads the session cart with the customer credential and maps 401', async () => {
    const fetchMock = vi.fn().mockResolvedValue({ status: 200, ok: true, json: async () => summary() });
    vi.stubGlobal('fetch', fetchMock);
    await defaultAssistantCartApi.cart('s 1');
    expect(fetchMock.mock.calls[0][0]).toBe('/api/v1/assistant/sessions/s%201/cart');
    expect((fetchMock.mock.calls[0][1] as RequestInit).headers).toMatchObject({ Authorization: 'Bearer r-token' });

    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ status: 401, ok: false }));
    await expect(defaultAssistantCartApi.cart('s1')).rejects.toBeInstanceOf(UnauthorizedError);
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ status: 500, ok: false }));
    await expect(defaultAssistantCartApi.cart('s1')).rejects.toThrow('Could not load');
  });
});
