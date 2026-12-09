import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { defaultApi, rangeDates, Reports, type ReportsApi, type RevenueReportDto } from './Reports';
import type { Money } from './operationsApi';

afterEach(() => {
  vi.unstubAllGlobals();
  sessionStorage.clear();
});

const NOW = new Date('2026-12-09T12:00:00Z');
const m = (minor: number): Money => ({ amount: minor / 100, minor, currency: 'USD' });

const report = (over: Partial<RevenueReportDto> = {}): RevenueReportDto => ({
  from: '2026-11-10', to: '2026-12-09', scope: 'All locations', empty: false,
  revenue: m(18425000), gross: m(18600000), refunds: m(175000), bookings: 212, orders: 212, averageOrder: m(86900),
  byLocation: [
    { key: 'a', label: 'Dallas-Fort Worth', revenue: m(9820000), bookings: 112, gross: m(9900000), refunds: m(80000) },
    { key: 'b', label: 'Atlanta', revenue: m(8605000), bookings: 100, gross: m(8700000), refunds: m(95000) },
  ],
  bySeason: [{ key: 'Fall 2026', label: 'Fall 2026', revenue: m(18425000), bookings: 212, gross: m(18600000), refunds: m(175000) }],
  discounts: [{ name: 'Early bird', uses: 14, amount: m(70000) }],
  giftRedemptions: [{ locationId: 'a', locationName: 'Dallas-Fort Worth', redemptions: 3 }],
  loyalty: { earnedPoints: 5000, redeemedPoints: 500, reversedPoints: 120, restoredPoints: 0, entries: 9 },
  ...over,
});

const show = (api: ReportsApi) => render(<MemoryRouter><Reports api={api} now={NOW} /></MemoryRouter>);
const ok = (r: RevenueReportDto) => ({ get: vi.fn().mockResolvedValue({ kind: 'ok', value: r }) });

describe('Reports (SCR-038)', () => {
  it('shows the loading state first', () => {
    show({ get: () => new Promise(() => {}) });
    expect(screen.getByRole('status')).toHaveAttribute('aria-busy', 'true');
    expect(screen.getByText('Loading report...')).toBeInTheDocument();
  });

  it('shows only revenue, bookings and average order as headline measures with the per-location breakdown (AC-096)', async () => {
    show(ok(report()));
    expect(await screen.findByRole('heading', { name: 'Reports: revenue and bookings' })).toBeInTheDocument();
    expect(screen.getByText('$184,250.00', { selector: 'strong' })).toBeInTheDocument();
    expect(screen.getByText('212', { selector: 'strong' })).toBeInTheDocument();
    expect(screen.getByText('$869.00')).toBeInTheDocument();
    const table = screen.getByRole('region', { name: 'Revenue and bookings by location' });
    expect(within(table).getByRole('row', { name: /Dallas-Fort Worth \$98,200\.00 112/ })).toBeInTheDocument();
    expect(within(table).getByRole('row', { name: /Atlanta/ })).toBeInTheDocument();
    expect(screen.getByText(/net of refunds/)).toHaveTextContent('$186,000.00 sold, $1,750.00 refunded');
  });

  it('shows revenue by season and the supporting tables (AC-095)', async () => {
    show(ok(report()));
    const season = await screen.findByRole('region', { name: 'Revenue and bookings by season' });
    expect(within(season).getByRole('row', { name: /Fall 2026 \$184,250\.00 212/ })).toBeInTheDocument();
    expect(within(screen.getByRole('region', { name: 'Discount usage' })).getByRole('row', { name: /Early bird 14 \$700\.00/ })).toBeInTheDocument();
    expect(within(screen.getByRole('region', { name: 'Gift redemptions' })).getByRole('row', { name: /Dallas-Fort Worth 3/ })).toBeInTheDocument();
    expect(within(screen.getByRole('region', { name: 'Loyalty activity' })).getByText('5000 pts')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Reports by package' })).toHaveAttribute('href', '/admin/reports/packages');
  });

  it('shows fallbacks for empty supporting tables', async () => {
    show(ok(report({ discounts: [], giftRedemptions: [] })));
    expect(await screen.findByText('No discounts used in this range.')).toBeInTheDocument();
    expect(screen.getByText('No gifts redeemed in this range.')).toBeInTheDocument();
  });

  it('reloads with the chosen range and location', async () => {
    const api = ok(report());
    show(api);
    await screen.findByRole('heading', { name: 'Reports: revenue and bookings' });
    expect(api.get).toHaveBeenLastCalledWith({ from: '2026-11-10', to: '2026-12-09', locationId: undefined });
    await userEvent.selectOptions(screen.getByLabelText('Range'), 'year');
    expect(api.get).toHaveBeenLastCalledWith({ from: '2026-01-01', to: '2026-12-09', locationId: undefined });
    await userEvent.selectOptions(await screen.findByLabelText('Location'), 'b');
    expect(api.get).toHaveBeenLastCalledWith({ from: '2026-01-01', to: '2026-12-09', locationId: 'b' });
  });

  it('shows the empty state', async () => {
    show(ok(report({ empty: true })));
    expect(await screen.findByText('No data for this range')).toBeInTheDocument();
    expect(screen.getByText('Pick a wider date range.')).toBeInTheDocument();
  });

  it('shows forbidden and error states', async () => {
    const { unmount } = show({ get: vi.fn().mockResolvedValue({ kind: 'forbidden' }) });
    expect(await screen.findByText('Not permitted (403)')).toBeInTheDocument();
    unmount();
    show({ get: vi.fn().mockRejectedValue(new Error('boom')) });
    expect(await screen.findByRole('alert')).toHaveTextContent('We could not load this page');
  });

  it('computes range dates', () => {
    expect(rangeDates('30', NOW)).toEqual({ from: '2026-11-10', to: '2026-12-09' });
    expect(rangeDates('90', NOW).from).toBe('2026-09-11');
    expect(rangeDates('year', NOW).from).toBe('2026-01-01');
  });

  it('defaultApi sends the staff token and query', async () => {
    sessionStorage.setItem('spark.staff.session', JSON.stringify({ accessToken: 'tok' }));
    const fetchMock = vi.fn().mockResolvedValue({ status: 200, json: async () => report() });
    vi.stubGlobal('fetch', fetchMock);
    const r = await defaultApi.get({ from: '2026-12-01', to: '2026-12-31', locationId: 'l1' });
    expect(r.kind).toBe('ok');
    expect(fetchMock.mock.calls[0][0]).toBe('/api/v1/staff/reports/revenue-bookings?from=2026-12-01&to=2026-12-31&locationId=l1');
    expect((fetchMock.mock.calls[0][1] as RequestInit).headers).toMatchObject({ Authorization: 'Bearer tok' });
  });

  it('defaultApi reports unauthenticated without a token', async () => {
    expect(await defaultApi.get({ from: '2026-12-01', to: '2026-12-31' })).toEqual({ kind: 'unauthenticated' });
  });
});
