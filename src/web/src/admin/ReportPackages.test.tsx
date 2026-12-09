import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { defaultApi, ReportPackages, toCsv, type PackageReportDto, type PackageReportsApi, type PackageRowDto } from './ReportPackages';
import type { Money } from './operationsApi';

afterEach(() => {
  vi.unstubAllGlobals();
  sessionStorage.clear();
});

const NOW = new Date('2026-12-09T12:00:00Z');
const m = (minor: number): Money => ({ amount: minor / 100, minor, currency: 'USD' });
const row = (over: Partial<PackageRowDto>): PackageRowDto => ({
  key: 'k', label: 'Fall Cozy Home', bookings: 133, interiorBookings: 58, exteriorBookings: 34, bothBookings: 41, revenue: m(6120000), addOnRevenue: m(150000), extraRoomRevenue: m(260000), ...over,
});

const report = (over: Partial<PackageReportDto> = {}): PackageReportDto => ({
  from: '2026-11-10', to: '2026-12-09', scope: 'All locations', groupBy: 'package', empty: false,
  rows: [row({}), row({ key: 'r', label: 'Retired Winter Glow, "Classic"', bookings: 10, interiorBookings: 10, exteriorBookings: 0, bothBookings: 0, revenue: m(500000), addOnRevenue: m(0), extraRoomRevenue: m(0) })],
  totals: row({ key: 'total', label: 'Total', bookings: 143, interiorBookings: 68, exteriorBookings: 34, bothBookings: 41, revenue: m(6620000), addOnRevenue: m(150000), extraRoomRevenue: m(260000) }),
  headline: { revenue: m(6620000), bookings: 143 }, reconciles: true, ...over,
});

const show = (api: PackageReportsApi, onExport = vi.fn()) => render(<MemoryRouter><ReportPackages api={api} now={NOW} onExport={onExport} /></MemoryRouter>);
const ok = (r: PackageReportDto) => ({ get: vi.fn().mockResolvedValue({ kind: 'ok', value: r }) });

describe('ReportPackages (SCR-039)', () => {
  it('shows the loading state first', () => {
    show({ get: () => new Promise(() => {}) });
    expect(screen.getByRole('status')).toHaveAttribute('aria-busy', 'true');
  });

  it('lists packages with part bookings, revenue, separate extra-room and add-on revenue and totals (AC-097)', async () => {
    show(ok(report()));
    expect(await screen.findByRole('heading', { name: 'Reports by package' })).toBeInTheDocument();
    const table = screen.getByRole('region', { name: /Revenue and bookings by package/ });
    expect(within(table).getByRole('row', { name: /Fall Cozy Home 58 34 41 \$61,200\.00 \$2,600\.00 \$1,500\.00/ })).toBeInTheDocument();
    expect(within(table).getByRole('row', { name: /Retired Winter Glow/ })).toBeInTheDocument();
    expect(within(table).getByRole('row', { name: /Total 68 34 41 \$66,200\.00/ })).toBeInTheDocument();
    expect(screen.getByText(/match the headline report/)).toHaveTextContent('143 bookings and $66,200.00 revenue match the headline report.');
  });

  it('flags totals that do not reconcile', async () => {
    show(ok(report({ reconciles: false, headline: { revenue: m(1), bookings: 1 } })));
    expect(await screen.findByText(/do not match the headline report/)).toBeInTheDocument();
  });

  it('regroups by part and tier through the chips', async () => {
    const api = ok(report());
    show(api);
    await screen.findByRole('heading', { name: 'Reports by package' });
    expect(api.get).toHaveBeenLastCalledWith('package', { from: '2026-11-10', to: '2026-12-09' });
    await userEvent.click(screen.getByRole('button', { name: 'By tier' }));
    expect(api.get).toHaveBeenLastCalledWith('tier', { from: '2026-11-10', to: '2026-12-09' });
    expect(await screen.findByRole('button', { name: 'By tier' })).toHaveAttribute('aria-pressed', 'true');
    await userEvent.click(screen.getByRole('button', { name: 'By part' }));
    expect(api.get).toHaveBeenLastCalledWith('part', { from: '2026-11-10', to: '2026-12-09' });
    await userEvent.selectOptions(await screen.findByLabelText('Range'), 'year');
    expect(api.get).toHaveBeenLastCalledWith('part', { from: '2026-01-01', to: '2026-12-09' });
  });

  it('exports the report as CSV', async () => {
    const onExport = vi.fn();
    show(ok(report()), onExport);
    await userEvent.click(await screen.findByRole('button', { name: 'Export CSV' }));
    const csv = onExport.mock.calls[0][0] as string;
    expect(csv.split('\n')[0]).toBe('Package,Bookings,Interior bookings,Exterior bookings,Both,Revenue,Extra-room revenue,Add-on revenue');
    expect(csv).toContain('"Retired Winter Glow, ""Classic""",10,10,0,0,5000.00,0.00,0.00');
  });

  it('builds CSV rows', () => {
    expect(toCsv('Tier', [row({ label: 'Essential' })]).split('\n')[1]).toBe('Essential,133,58,34,41,61200.00,2600.00,1500.00');
  });

  it('shows the empty state', async () => {
    show(ok(report({ empty: true, rows: [] })));
    expect(await screen.findByText('No package sales yet')).toBeInTheDocument();
    expect(screen.getByText('Reports fill in as orders are confirmed.')).toBeInTheDocument();
  });

  it('shows forbidden and error states', async () => {
    const { unmount } = show({ get: vi.fn().mockResolvedValue({ kind: 'forbidden' }) });
    expect(await screen.findByText('Not permitted (403)')).toBeInTheDocument();
    unmount();
    show({ get: vi.fn().mockRejectedValue(new Error('boom')) });
    expect(await screen.findByRole('alert')).toHaveTextContent('We could not load this page');
  });

  it('defaultApi sends the group and range with the staff token', async () => {
    sessionStorage.setItem('spark.staff.session', JSON.stringify({ accessToken: 'tok' }));
    const fetchMock = vi.fn().mockResolvedValue({ status: 200, json: async () => report() });
    vi.stubGlobal('fetch', fetchMock);
    const r = await defaultApi.get('part', { from: '2026-12-01', to: '2026-12-31', locationId: 'l1' });
    expect(r.kind).toBe('ok');
    expect(fetchMock.mock.calls[0][0]).toBe('/api/v1/staff/reports/packages?groupBy=part&from=2026-12-01&to=2026-12-31&locationId=l1');
    expect((fetchMock.mock.calls[0][1] as RequestInit).headers).toMatchObject({ Authorization: 'Bearer tok' });
  });

  it('defaultApi reports unauthenticated without a token', async () => {
    expect(await defaultApi.get('package', { from: '2026-12-01', to: '2026-12-31' })).toEqual({ kind: 'unauthenticated' });
  });
});
