import { render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { PastDueQueue, defaultApi, type PastDueApi, type PastDueData, type PastDueRowData } from './PastDueQueue';

afterEach(() => {
  vi.unstubAllGlobals();
  sessionStorage.clear();
});

const row = (over: Partial<PastDueRowData> = {}): PastDueRowData => ({
  id: 'i1', orderNumber: 'SP-1A2B3C4D', customer: 'Jordan Rivera', sequence: 2, installmentCount: 3,
  amount: { amount: 909.3, minor: 90930, currency: 'USD' }, daysLate: 6, customerEmailed: true, locationName: 'Dallas-Fort Worth', ...over,
});
const data = (items: PastDueRowData[] = [row()], over: Partial<PastDueData> = {}): PastDueData => ({ scope: 'Dallas-Fort Worth', locationScoped: true, items, ...over });
const makeApi = (value: PastDueData = data(), result?: unknown): PastDueApi => ({ list: vi.fn().mockResolvedValue(result ?? { kind: 'ok', value }) });
const show = (api: PastDueApi) => render(<MemoryRouter><PastDueQueue api={api} /></MemoryRouter>);

describe('PastDueQueue (SCR-046)', () => {
  it('shows the loading state first', () => {
    show({ list: () => new Promise(() => {}) });
    expect(screen.getByText('Loading past-due installments...')).toBeInTheDocument();
  });

  it('AC-112: lists past-due installments with order, customer, installment, amount, days late and whether the customer was emailed', async () => {
    show(makeApi(data([row(), row({ id: 'i2', orderNumber: 'SP-9Z', customer: 'Lee Park', sequence: 3, daysLate: 2, customerEmailed: false })])));

    expect(await screen.findByRole('heading', { name: 'Past-due installments' })).toBeInTheDocument();
    const table = screen.getByRole('table', { name: 'Past due' });
    expect(table).toHaveTextContent('SP-1A2B3C4D');
    expect(table).toHaveTextContent('Jordan Rivera');
    expect(table).toHaveTextContent('2 of 3');
    expect(table).toHaveTextContent('$909.30');
    expect(screen.getByText('6')).toBeInTheDocument();
    expect(screen.getByText('Yes')).toBeInTheDocument();
    expect(screen.getByText('No')).toBeInTheDocument();
    expect(screen.getByText('Dallas-Fort Worth')).toBeInTheDocument();
    expect(screen.getByText('Location-scoped')).toBeInTheDocument();
    expect(screen.getByText('Orders are never auto-cancelled for a failed charge.')).toBeInTheDocument();
    expect(screen.getByRole('region', { name: 'Past-due installments: default state' })).toBeInTheDocument();
  });

  it('does not show the location-scoped tag for central admin', async () => {
    show(makeApi(data([row()], { scope: 'All locations', locationScoped: false })));

    expect(await screen.findByText('All locations')).toBeInTheDocument();
    expect(screen.queryByText('Location-scoped')).not.toBeInTheDocument();
  });

  it('shows the empty state', async () => {
    show(makeApi(data([])));

    expect(await screen.findByText('Nothing past due')).toBeInTheDocument();
    expect(screen.getByText('All installments are current.')).toBeInTheDocument();
    expect(screen.getByRole('region', { name: 'Past-due installments: empty state' })).toBeInTheDocument();
  });

  it('shows forbidden, signed-out and error states', async () => {
    const forbidden = show(makeApi(undefined, { kind: 'forbidden' }));
    expect(await screen.findByText('Not permitted (403)')).toBeInTheDocument();
    forbidden.unmount();

    const signedOut = show(makeApi(undefined, { kind: 'unauthenticated' }));
    expect(await screen.findByRole('link', { name: 'Staff sign-in' })).toBeInTheDocument();
    signedOut.unmount();

    show({ list: vi.fn().mockRejectedValue(new Error('x')) });
    expect(await screen.findByRole('alert')).toHaveTextContent('We could not load this page');
  });

  it('defaultApi reads the staff queue with the staff token', async () => {
    sessionStorage.setItem('spark.staff.session', JSON.stringify({ accessToken: 'tok' }));
    const fetchMock = vi.fn().mockResolvedValue({ status: 200, json: async () => data() });
    vi.stubGlobal('fetch', fetchMock);

    const r = await defaultApi.list();

    expect(r.kind).toBe('ok');
    expect(fetchMock.mock.calls[0][0]).toBe('/api/v1/staff/installments/past-due');
    expect((fetchMock.mock.calls[0][1] as RequestInit).headers).toMatchObject({ Authorization: 'Bearer tok' });
  });
});
