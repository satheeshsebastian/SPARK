import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { OrderAdmin, defaultApi, type OrderAdminApi } from './OrderAdmin';
import type { BookingDto, OrderDetailDto } from './operationsApi';

afterEach(() => {
  vi.unstubAllGlobals();
  sessionStorage.clear();
});

const money = (minor: number) => ({ amount: minor / 100, minor, currency: 'USD' });

const order = (over: Partial<BookingDto> = {}): BookingDto => ({
  orderId: 'o1', orderNumber: 'SP-10441', locationId: 'l1', locationName: 'Plano',
  customer: { name: 'Jordan Rivera', phone: '555-0100', email: 'jordan@example.com', masked: false },
  home: 'Maple Lane', address: '412 Maple St, Plano TX 75074', packageAndScope: 'Fall Cozy Home (both parts)', serviceDate: '2026-12-14',
  status: 'CONFIRMED', staffNote: null, items: ['Mantel garland'], total: money(108250), isGift: false, ...over,
});

const detail = (over: Partial<OrderDetailDto> = {}): OrderDetailDto => ({
  order: order(),
  lines: [{ description: 'Fall Cozy Home', tier: 'Signature', scope: 'Both', price: money(100000), total: money(108250), items: ['Mantel garland'] }],
  refunded: money(0), refundable: money(108250), giftSent: false, refunds: [], openRequests: [], ...over,
});

const makeApi = (d: OrderDetailDto = detail(), over: Partial<OrderAdminApi> = {}): OrderAdminApi => ({
  load: vi.fn().mockResolvedValue({ kind: 'ok', value: d }),
  setStatus: vi.fn().mockResolvedValue({ kind: 'ok', value: { status: 'IN_PROGRESS', label: 'In progress', note: null } }),
  refund: vi.fn().mockResolvedValue({ kind: 'ok', value: { refunded: money(43000), refundable: money(65250) } }),
  ...over,
});

const show = (api: OrderAdminApi) => render(<MemoryRouter><OrderAdmin api={api} orderId="o1" /></MemoryRouter>);

describe('OrderAdmin (SCR-042)', () => {
  it('shows the loading state first', () => {
    show(makeApi(detail(), { load: () => new Promise(() => {}) }));
    expect(screen.getByText('Loading order...')).toBeInTheDocument();
  });

  it('shows the read-only snapshot with price and total for admins', async () => {
    show(makeApi());
    expect(await screen.findByRole('heading', { name: 'Order SP-10441' })).toBeInTheDocument();
    expect(screen.getByText('Read-only. Catalog edits do not change it.')).toBeInTheDocument();
    expect(screen.getByText('Total $1,082.50')).toBeInTheDocument();
    expect(screen.getByText(/jordan@example.com/)).toBeInTheDocument();
  });

  it('saves the staff status and tells the staff member the customer sees it (AC-091)', async () => {
    const api = makeApi();
    show(api);
    await screen.findByRole('heading', { name: 'Order SP-10441' });
    await userEvent.selectOptions(screen.getByLabelText('Status'), 'IN_PROGRESS');
    await userEvent.type(screen.getByLabelText('Note for the customer'), 'Crew on site');
    await userEvent.click(screen.getByRole('button', { name: 'Save status' }));
    expect(api.setStatus).toHaveBeenCalledWith('o1', 'IN_PROGRESS', 'Crew on site');
    expect(await screen.findByText(/Status saved: In progress/)).toBeInTheDocument();
  });

  it('issues a refund and confirms it is audited (AC-092)', async () => {
    const api = makeApi();
    show(api);
    await screen.findByRole('heading', { name: 'Order SP-10441' });
    await userEvent.type(screen.getByLabelText('Amount'), '430');
    await userEvent.type(screen.getByLabelText('Reason'), 'Customer unhappy');
    await userEvent.click(screen.getByRole('button', { name: 'Issue refund' }));
    expect(api.refund).toHaveBeenCalledWith('o1', 43000, 'Customer unhappy');
    expect(await screen.findByText('Refund recorded and written to the audit log.')).toBeInTheDocument();
  });

  it('shows field errors from a rejected refund', async () => {
    show(makeApi(detail(), { refund: vi.fn().mockResolvedValue({ kind: 'invalid', errors: { amount: 'Amount is too high.', reason: 'Give a reason.' } }) }));
    await screen.findByRole('heading', { name: 'Order SP-10441' });
    await userEvent.click(screen.getByRole('button', { name: 'Issue refund' }));
    expect(await screen.findByText('Amount is too high.')).toBeInTheDocument();
    expect(screen.getByText('Give a reason.')).toBeInTheDocument();
  });

  it('explains a non-refundable sent gift and offers no refund form (AC-093)', async () => {
    show(makeApi(detail({ giftSent: true })));
    expect(await screen.findByText(/already been sent/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Issue refund' })).not.toBeInTheDocument();
  });

  it('shows the server message when a refund is refused with GIFT_NON_REFUNDABLE (AC-093)', async () => {
    show(makeApi(detail(), { refund: vi.fn().mockResolvedValue({ kind: 'rule', code: 'GIFT_NON_REFUNDABLE', message: 'A sent gift is non-refundable.' }) }));
    await screen.findByRole('heading', { name: 'Order SP-10441' });
    await userEvent.click(screen.getByRole('button', { name: 'Issue refund' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('A sent gift is non-refundable.');
  });

  it('masks contact and blocks refunds for crew managers (AC-094)', async () => {
    show(makeApi(detail({ order: order({ customer: { name: 'Jordan Rivera', phone: '555-0100', email: 'j***@example.com', masked: true }, total: null }) })));
    expect(await screen.findByText(/j\*\*\*@example.com/)).toBeInTheDocument();
    expect(screen.getByText(/cannot issue refunds/)).toBeInTheDocument();
    expect(screen.queryByText(/^Total/)).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Issue refund' })).not.toBeInTheDocument();
  });

  it('shows not-found, forbidden and error states', async () => {
    const { unmount } = show(makeApi(detail(), { load: vi.fn().mockResolvedValue({ kind: 'notfound' }) }));
    expect(await screen.findByText('Order not found')).toBeInTheDocument();
    unmount();
    const second = show(makeApi(detail(), { load: vi.fn().mockResolvedValue({ kind: 'forbidden' }) }));
    expect(await screen.findByText('Not permitted (403)')).toBeInTheDocument();
    second.unmount();
    show(makeApi(detail(), { load: vi.fn().mockRejectedValue(new Error('x')) }));
    expect(await screen.findByRole('alert')).toBeInTheDocument();
  });

  it('defaultApi posts the refund body with the staff token', async () => {
    sessionStorage.setItem('spark.staff.session', JSON.stringify({ accessToken: 'tok' }));
    const fetchMock = vi.fn().mockResolvedValue({ status: 422, json: async () => ({ code: 'GIFT_NON_REFUNDABLE', message: 'No.' }) });
    vi.stubGlobal('fetch', fetchMock);
    const r = await defaultApi.refund('o1', 100, 'why');
    expect(r).toEqual({ kind: 'rule', code: 'GIFT_NON_REFUNDABLE', message: 'No.' });
    expect(fetchMock.mock.calls[0][0]).toBe('/api/v1/staff/orders/o1/refund');
    expect(JSON.parse((fetchMock.mock.calls[0][1] as RequestInit).body as string)).toEqual({ amountMinor: 100, reason: 'why' });
  });
});
