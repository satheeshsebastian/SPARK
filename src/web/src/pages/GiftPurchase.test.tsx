import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { UnauthorizedError } from './Profile';
import { GiftFieldErrors, GiftPurchase, defaultGiftApi, selectionFrom, type GiftApi, type GiftTerms } from './GiftPurchase';

const terms: GiftTerms = {
  version: 2,
  nonRefundable: 'Gifts are non-refundable once sent.',
  terms: 'Gift cards expire after twelve months.',
  restrictions: ['The recipient\'s home must be inside a SPARK service area when they choose their date.', 'Current service areas: Plano.'],
  serviceAreas: [{ name: 'Plano', postalCodes: ['75074'] }],
  earliestSendDate: '2026-10-01',
  latestSendDate: '2027-10-01',
};

const created = { id: 'g1', packageName: 'Fall Cozy Home', recipientEmail: 'sam@example.com', sendDate: '2026-10-15', price: { amount: 990, minor: 99000, currency: 'USD' } };

function api(over: Partial<GiftApi> = {}): GiftApi {
  return { terms: vi.fn(() => Promise.resolve(terms)), create: vi.fn(() => Promise.resolve(created)), ...over };
}

const URL = '/gift?packageId=p1&scope=BOTH&tierId=t1&rooms=3&roomTypes=r1,r1,r2&addOns=x1:2';

function setup(a: GiftApi, url = URL) {
  render(
    <MemoryRouter initialEntries={[url]}>
      <Routes>
        <Route path="/gift" element={<GiftPurchase api={a} />} />
        <Route path="/signin" element={<h1>Sign in page</h1>} />
        <Route path="/cart" element={<h1>Cart page</h1>} />
        <Route path="/packages" element={<h1>Packages page</h1>} />
      </Routes>
    </MemoryRouter>,
  );
}

beforeEach(() => sessionStorage.setItem('spark.session', JSON.stringify({ accessToken: 'a', refreshToken: 'r-token' })));
afterEach(() => {
  sessionStorage.clear();
  vi.unstubAllGlobals();
});

async function fill(email = 'sam@example.com') {
  await userEvent.type(screen.getByLabelText('Recipient name'), 'Sam Park');
  if (email) await userEvent.type(screen.getByLabelText('Recipient email'), email);
  await userEvent.type(screen.getByLabelText('Message'), 'Enjoy the season!');
}

describe('GiftPurchase', () => {
  it('AC-063: shows loading, then the non-refundable terms and service-area restrictions before any payment', async () => {
    setup(api());

    expect(screen.getByRole('region', { name: 'Gift a package: loading state' })).toBeInTheDocument();
    expect(await screen.findByRole('heading', { name: 'Gift a package' })).toBeInTheDocument();
    expect(screen.getByText('Gifts are non-refundable once sent.')).toBeInTheDocument();
    expect(screen.getByText('Gift cards expire after twelve months.')).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Service-area restrictions' })).toBeInTheDocument();
    expect(screen.getByText('Current service areas: Plano.')).toBeInTheDocument();
    expect(screen.getByRole('checkbox', { name: /I accept the gift terms/ })).not.toBeChecked();
  });

  it('AC-063: does not add the gift until the terms are accepted', async () => {
    const a = api();
    setup(a);
    await screen.findByRole('heading', { name: 'Gift a package' });
    await fill();

    await userEvent.click(screen.getByRole('button', { name: 'Add gift to cart' }));

    expect(a.create).not.toHaveBeenCalled();
    expect(screen.getByRole('alert')).toHaveTextContent('Accept the gift terms to continue.');
  });

  it('AC-062: sends the package selection, recipient email, message, send date and terms acceptance', async () => {
    const a = api();
    setup(a);
    await screen.findByRole('heading', { name: 'Gift a package' });
    await fill();
    const date = screen.getByLabelText('Send date');
    await userEvent.clear(date);
    await userEvent.type(date, '2026-10-15');
    await userEvent.click(screen.getByRole('checkbox', { name: /I accept the gift terms/ }));

    await userEvent.click(screen.getByRole('button', { name: 'Add gift to cart' }));

    expect(a.create).toHaveBeenCalledWith({
      packageId: 'p1', scope: 'BOTH', tierId: 't1', rooms: 3, roomTypes: ['r1', 'r1', 'r2'], areas: [], addOns: [{ addOnId: 'x1', qty: 2 }],
      recipientName: 'Sam Park', recipientEmail: 'sam@example.com', message: 'Enjoy the season!', sendDate: '2026-10-15', termsAccepted: true,
    });
    expect(await screen.findByRole('status')).toHaveTextContent('Gift added to your cart.');
    expect(screen.getByText('$990.00')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('link', { name: 'Go to cart' }));
    expect(await screen.findByRole('heading', { name: 'Cart page' })).toBeInTheDocument();
  });

  it('error state: an invalid recipient email is reported and nothing is sent', async () => {
    const a = api();
    setup(a);
    await screen.findByRole('heading', { name: 'Gift a package' });
    await fill('nope');
    await userEvent.click(screen.getByRole('checkbox', { name: /I accept the gift terms/ }));

    await userEvent.click(screen.getByRole('button', { name: 'Add gift to cart' }));

    expect(a.create).not.toHaveBeenCalled();
    expect(screen.getByRole('alert')).toHaveTextContent('Enter a valid recipient email address.');
    expect(screen.getByLabelText('Recipient email')).toHaveAttribute('aria-invalid', 'true');
  });

  it('error state: shows the server field errors', async () => {
    const a = api({ create: vi.fn(() => Promise.reject(new GiftFieldErrors({ sendDate: 'The send date cannot be in the past.' }))) });
    setup(a);
    await screen.findByRole('heading', { name: 'Gift a package' });
    await fill();
    await userEvent.click(screen.getByRole('checkbox', { name: /I accept the gift terms/ }));

    await userEvent.click(screen.getByRole('button', { name: 'Add gift to cart' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('The send date cannot be in the past.');
  });

  it('error state: shows a failure message when the gift cannot be added', async () => {
    const a = api({ create: vi.fn(() => Promise.reject(new Error('Booking for Fall 2026 is closed.'))) });
    setup(a);
    await screen.findByRole('heading', { name: 'Gift a package' });
    await fill();
    await userEvent.click(screen.getByRole('checkbox', { name: /I accept the gift terms/ }));

    await userEvent.click(screen.getByRole('button', { name: 'Add gift to cart' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('Booking for Fall 2026 is closed.');
  });

  it('error state: when the terms cannot load it offers a retry', async () => {
    const terms2 = vi.fn().mockRejectedValueOnce(new Error('boom')).mockResolvedValue(terms);
    setup(api({ terms: terms2 }));

    expect(await screen.findByRole('alert')).toHaveTextContent('We could not load the gift terms.');
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }));

    expect(await screen.findByText('Gifts are non-refundable once sent.')).toBeInTheDocument();
  });

  it('sends a signed-out visitor to sign in', async () => {
    setup(api({ terms: vi.fn(() => Promise.reject(new UnauthorizedError())) }));

    expect(await screen.findByRole('heading', { name: 'Sign in page' })).toBeInTheDocument();
  });

  it('asks for a package when none was chosen and disables adding', async () => {
    setup(api(), '/gift');

    expect(await screen.findByRole('link', { name: 'Browse packages' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Add gift to cart' })).toBeDisabled();
  });

  it('reads the selection from the address', () => {
    expect(selectionFrom(new URLSearchParams('packageId=p&scope=interior&rooms=2'))).toMatchObject({ packageId: 'p', scope: 'INTERIOR', rooms: 2, tierId: null });
    expect(selectionFrom(new URLSearchParams('scope=BOTH'))).toBeNull();
    expect(selectionFrom(new URLSearchParams('packageId=p&scope=nope'))).toBeNull();
  });

  it('defaultGiftApi reads the terms and posts the gift with the session token', async () => {
    const fetchMock = vi.fn()
      .mockResolvedValueOnce({ ok: true, status: 200, json: () => Promise.resolve(terms) })
      .mockResolvedValueOnce({ ok: true, status: 201, json: () => Promise.resolve(created) })
      .mockResolvedValueOnce({ ok: false, status: 400, json: () => Promise.resolve({ errors: { termsAccepted: 'Accept.' } }) })
      .mockResolvedValueOnce({ ok: false, status: 401, json: () => Promise.resolve({}) });
    vi.stubGlobal('fetch', fetchMock);
    const req = { packageId: 'p1', scope: 'BOTH', tierId: null, rooms: 3, roomTypes: [], areas: [], addOns: [], recipientName: '', recipientEmail: 'a@b.co', message: '', sendDate: '2026-10-15', termsAccepted: true };

    await expect(defaultGiftApi.terms()).resolves.toEqual(terms);
    await expect(defaultGiftApi.create(req)).resolves.toEqual(created);
    await expect(defaultGiftApi.create(req)).rejects.toBeInstanceOf(GiftFieldErrors);
    await expect(defaultGiftApi.create(req)).rejects.toBeInstanceOf(UnauthorizedError);

    expect(fetchMock.mock.calls[0][0]).toBe('/api/v1/me/gifts/terms');
    expect(fetchMock.mock.calls[1][0]).toBe('/api/v1/gifts');
    expect((fetchMock.mock.calls[1][1] as RequestInit).method).toBe('POST');
  });
});
