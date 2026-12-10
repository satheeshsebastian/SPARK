import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { ChangeReview, defaultApi, type ChangeReviewApi, type ChangeReviewItem } from './ChangeReview';

afterEach(() => {
  vi.unstubAllGlobals();
  sessionStorage.clear();
});

const item = (over: Partial<ChangeReviewItem> = {}): ChangeReviewItem => ({
  id: 'r1', number: 'CR-0031', orderId: 'o1', orderNumber: 'SP-10482', customerName: 'Jordan Rivera', type: 'CHANGE', status: 'OPEN',
  reason: 'Can we move the Christmas install to Dec 16?', requestedDate: null, createdUtc: '2026-12-09T10:00:00Z', locationId: 'l1', locationName: 'Dallas-Fort Worth',
  decisionReason: null, decidedUtc: null, refundPending: false, ...over,
});

const cancel = item({ id: 'r2', number: 'CR-0029', orderId: 'o2', orderNumber: 'SP-10440', type: 'CANCEL', reason: 'Cancel the order' });

const makeApi = (items: ChangeReviewItem[] = [item(), cancel], over: Partial<ChangeReviewApi> = {}): ChangeReviewApi => ({
  list: vi.fn().mockResolvedValue({ kind: 'ok', value: { scope: [{ id: 'l1', name: 'Dallas-Fort Worth' }], items } }),
  decide: vi.fn().mockResolvedValue({ kind: 'ok', value: { request: item({ status: 'APPROVED' }), auditEntryId: 'a1', customerEmailed: true, refundCreated: false } }),
  ...over,
});

const show = (api: ChangeReviewApi) => render(<MemoryRouter><ChangeReview api={api} /></MemoryRouter>);

describe('ChangeReview (SCR-044)', () => {
  it('shows the loading state first', () => {
    show(makeApi([], { list: () => new Promise(() => {}) }));
    expect(screen.getByText('Loading requests...')).toBeInTheDocument();
  });

  it('lists the open requests of the location with scope', async () => {
    sessionStorage.setItem('spark.staff.session', JSON.stringify({ accessToken: 't', roles: ['LOCATION_ADMIN'] }));
    show(makeApi());
    expect(await screen.findByRole('heading', { name: 'Change and cancellation requests' })).toBeInTheDocument();
    expect(screen.getByText('Dallas-Fort Worth')).toBeInTheDocument();
    expect(screen.getByText(/signed in as Location Admin/)).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: /CR-0031/ })).toBeInTheDocument();
    expect(screen.getByText(/Order SP-10482 - Jordan Rivera/)).toBeInTheDocument();
    expect(screen.getByText(/Can we move the Christmas install to Dec 16\?/)).toBeInTheDocument();
    expect(screen.getAllByText('Open')).toHaveLength(2);
  });

  it('approves with a reason, tells staff the customer was emailed and reloads', async () => {
    const api = makeApi();
    show(api);
    await userEvent.type((await screen.findAllByLabelText(/Decision reason/))[0], 'Dec 16 is available.');
    await userEvent.click(screen.getByRole('button', { name: /Approve CR-0031/ }));
    expect(api.decide).toHaveBeenCalledWith('r1', 'APPROVE', 'Dec 16 is available.');
    expect(await screen.findByText('CR-0031 approved. Customer emailed. Decision audited.')).toBeInTheDocument();
    expect(api.list).toHaveBeenCalledTimes(2);
  });

  it('denies with a reason', async () => {
    const api = makeApi();
    show(api);
    await userEvent.type((await screen.findAllByLabelText(/Decision reason/))[0], 'Fully booked.');
    await userEvent.click(screen.getByRole('button', { name: /Deny CR-0031/ }));
    expect(api.decide).toHaveBeenCalledWith('r1', 'DENY', 'Fully booked.');
    expect(await screen.findByText(/CR-0031 denied\./)).toBeInTheDocument();
  });

  it('requires a reason before deciding', async () => {
    const api = makeApi();
    show(api);
    await userEvent.click(await screen.findByRole('button', { name: /Approve CR-0031/ }));
    expect(await screen.findByText('Enter a decision reason.')).toBeInTheDocument();
    expect(api.decide).not.toHaveBeenCalled();
  });

  it('approving a cancellation shows that no refund was created and links to the order', async () => {
    const api = makeApi();
    show(api);
    await userEvent.type((await screen.findAllByLabelText(/Decision reason/))[1], 'Cancelled per policy.');
    await userEvent.click(screen.getByRole('button', { name: /Approve CR-0029/ }));
    expect(await screen.findByText(/No refund was created automatically\./)).toBeInTheDocument();
    expect(screen.getByText(/refund pending admin review/)).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Open order to review refund' })).toHaveAttribute('href', '/admin/orders/o2');
    expect(document.querySelector('[data-state="approved"]')).not.toBeNull();
  });

  it('lists approved cancellations that await refund review', async () => {
    show(makeApi([item({ id: 'r3', number: 'CR-0020', type: 'CANCEL', status: 'APPROVED', refundPending: true, orderId: 'o3', orderNumber: 'SP-10001' })]));
    expect(await screen.findByRole('heading', { name: 'Refund pending admin review' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Open order SP-10001' })).toHaveAttribute('href', '/admin/orders/o3');
    expect(screen.queryByText('Queue is clear')).toBeNull();
  });

  it('shows the forbidden alert when another location refuses and the conflict message when already decided', async () => {
    const { unmount } = show(makeApi([item()], { decide: vi.fn().mockResolvedValue({ kind: 'forbidden' }) }));
    await userEvent.type(await screen.findByLabelText(/Decision reason/), 'x');
    await userEvent.click(screen.getByRole('button', { name: /Approve/ }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Not permitted (403)');
    unmount();
    show(makeApi([item()], { decide: vi.fn().mockResolvedValue({ kind: 'rule', code: 'ALREADY_DECIDED', message: 'This request has already been decided.' }) }));
    await userEvent.type(await screen.findByLabelText(/Decision reason/), 'x');
    await userEvent.click(screen.getByRole('button', { name: /Deny/ }));
    expect(await screen.findByRole('alert')).toHaveTextContent('already been decided');
  });

  it('shows a retry message when saving fails, and server validation errors', async () => {
    const { unmount } = show(makeApi([item()], { decide: vi.fn().mockRejectedValue(new Error('x')) }));
    await userEvent.type(await screen.findByLabelText(/Decision reason/), 'x');
    await userEvent.click(screen.getByRole('button', { name: /Approve/ }));
    expect(await screen.findByRole('alert')).toHaveTextContent('We could not save the decision');
    unmount();
    show(makeApi([item()], { decide: vi.fn().mockResolvedValue({ kind: 'invalid', errors: { reason: 'Keep the reason under 1000 characters.' } }) }));
    await userEvent.type(await screen.findByLabelText(/Decision reason/), 'x');
    await userEvent.click(screen.getByRole('button', { name: /Approve/ }));
    expect(await screen.findByText('Keep the reason under 1000 characters.')).toBeInTheDocument();
  });

  it('shows the empty state', async () => {
    show(makeApi([]));
    expect(await screen.findByText('Queue is clear')).toBeInTheDocument();
    expect(screen.getByText('No open requests for Dallas-Fort Worth.')).toBeInTheDocument();
  });

  it('shows forbidden and error states', async () => {
    const { unmount } = show(makeApi([], { list: vi.fn().mockResolvedValue({ kind: 'forbidden' }) }));
    expect(await screen.findByText('Not permitted (403)')).toBeInTheDocument();
    unmount();
    show(makeApi([], { list: vi.fn().mockRejectedValue(new Error('x')) }));
    expect(await screen.findByRole('alert')).toBeInTheDocument();
  });

  it('defaultApi lists all statuses and posts the decision', async () => {
    sessionStorage.setItem('spark.staff.session', JSON.stringify({ accessToken: 'tok' }));
    const fetchMock = vi.fn().mockResolvedValue({ status: 200, json: async () => ({}) });
    vi.stubGlobal('fetch', fetchMock);
    await defaultApi.list();
    await defaultApi.decide('r 1', 'DENY', 'No slot');
    expect(fetchMock.mock.calls[0][0]).toBe('/api/v1/staff/change-requests?status=ALL');
    expect(fetchMock.mock.calls[1][0]).toBe('/api/v1/staff/change-requests/r%201/decide');
    expect(JSON.parse((fetchMock.mock.calls[1][1] as RequestInit).body as string)).toEqual({ decision: 'DENY', reason: 'No slot' });
  });
});
