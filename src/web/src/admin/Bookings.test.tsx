import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { Bookings, defaultApi, type BookingsApi } from './Bookings';
import type { BookingDto } from './operationsApi';

afterEach(() => {
  vi.unstubAllGlobals();
  sessionStorage.clear();
});

const booking = (over: Partial<BookingDto> = {}): BookingDto => ({
  orderId: 'o1', orderNumber: 'SP-10441', locationId: 'l1', locationName: 'Plano',
  customer: { name: 'Jordan Rivera', phone: '555-0100', email: 'j***@example.com', masked: true },
  home: 'Maple Lane', address: '412 Maple St, Plano TX 75074', packageAndScope: 'Fall Cozy Home (both parts)', serviceDate: '2026-12-14',
  status: 'CONFIRMED', staffNote: null, items: ['Mantel garland'], total: null, isGift: false, ...over,
});

const show = (api: BookingsApi) => render(<MemoryRouter><Bookings api={api} /></MemoryRouter>);
const ok = (items: BookingDto[]) => ({ list: vi.fn().mockResolvedValue({ kind: 'ok', value: items }) });

describe('Bookings (SCR-041)', () => {
  it('shows the loading state first', () => {
    show({ list: () => new Promise(() => {}) });
    expect(screen.getByRole('status')).toHaveAttribute('aria-busy', 'true');
    expect(screen.getByText('Loading bookings...')).toBeInTheDocument();
  });

  it('lists bookings with a link to the order and masks contact for crew managers (AC-094)', async () => {
    show(ok([booking()]));
    expect(await screen.findByRole('heading', { name: 'Bookings' })).toBeInTheDocument();
    const row = screen.getByRole('row', { name: /SP-10441/ });
    expect(within(row).getByRole('link', { name: 'SP-10441' })).toHaveAttribute('href', '/admin/orders/o1');
    expect(within(row).getByText(/Jordan Rivera/)).toBeInTheDocument();
    expect(within(row).getByText('Confirmed')).toBeInTheDocument();
    expect(screen.getByText(/masked for your role/)).toBeInTheDocument();
  });

  it('filters by status (AC-091)', async () => {
    show(ok([booking(), booking({ orderId: 'o2', orderNumber: 'SP-10442', status: 'IN_PROGRESS' })]));
    await screen.findByRole('heading', { name: 'Bookings' });
    await userEvent.selectOptions(screen.getByLabelText('Status'), 'IN_PROGRESS');
    expect(screen.queryByRole('link', { name: 'SP-10441' })).not.toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'SP-10442' })).toBeInTheDocument();
  });

  it('shows the empty state', async () => {
    show(ok([]));
    expect(await screen.findByText('No bookings in this view')).toBeInTheDocument();
    expect(screen.getByText('Change the date range or location filter.')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Open an order' })).toBeInTheDocument();
  });

  it('shows forbidden and error states', async () => {
    const { unmount } = show({ list: vi.fn().mockResolvedValue({ kind: 'forbidden' }) });
    expect(await screen.findByText('Not permitted (403)')).toBeInTheDocument();
    unmount();
    show({ list: vi.fn().mockRejectedValue(new Error('boom')) });
    expect(await screen.findByRole('alert')).toHaveTextContent('We could not load this page');
  });

  it('defaultApi sends the staff token and unwraps items', async () => {
    sessionStorage.setItem('spark.staff.session', JSON.stringify({ accessToken: 'tok' }));
    const fetchMock = vi.fn().mockResolvedValue({ status: 200, json: async () => ({ items: [booking()] }) });
    vi.stubGlobal('fetch', fetchMock);
    const r = await defaultApi.list('l1');
    expect(r.kind).toBe('ok');
    expect(fetchMock.mock.calls[0][0]).toBe('/api/v1/staff/bookings?locationId=l1');
    expect((fetchMock.mock.calls[0][1] as RequestInit).headers).toMatchObject({ Authorization: 'Bearer tok' });
  });

  it('defaultApi reports unauthenticated without a token', async () => {
    expect(await defaultApi.list()).toEqual({ kind: 'unauthenticated' });
  });
});
