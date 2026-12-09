import { useState } from 'react';
import { call, dollars, type Money, type Result } from './operationsApi';
import { stateShell, usePage } from './operationsShell';
import { RANGES, rangeDates, type ReportQuery } from './Reports';

export type GroupBy = 'package' | 'part' | 'tier';

export interface PackageRowDto {
  key: string;
  label: string;
  bookings: number;
  interiorBookings: number;
  exteriorBookings: number;
  bothBookings: number;
  revenue: Money;
  addOnRevenue: Money;
  extraRoomRevenue: Money;
}

export interface PackageReportDto {
  from: string;
  to: string;
  scope: string;
  groupBy: GroupBy;
  empty: boolean;
  rows: PackageRowDto[];
  totals: PackageRowDto;
  headline: { revenue: Money; bookings: number };
  reconciles: boolean;
}

export interface PackageReportsApi {
  get: (groupBy: GroupBy, q: ReportQuery) => Promise<Result<PackageReportDto>>;
}

export const defaultApi: PackageReportsApi = {
  get: (groupBy, q) =>
    call<PackageReportDto>('GET', `/api/v1/staff/reports/packages?groupBy=${groupBy}&from=${q.from}&to=${q.to}${q.locationId ? `&locationId=${encodeURIComponent(q.locationId)}` : ''}`),
};

const GROUPS: { id: GroupBy; label: string; column: string }[] = [
  { id: 'package', label: 'By package', column: 'Package' },
  { id: 'part', label: 'By part', column: 'Part' },
  { id: 'tier', label: 'By tier', column: 'Tier' },
];

const cell = (s: string) => (/[",\n]/.test(s) ? `"${s.replace(/"/g, '""')}"` : s);

/** The CSV of the report: bookings by part, revenue (net of refunds) and the extra-room and add-on revenue as separate columns. */
export function toCsv(column: string, rows: PackageRowDto[]): string {
  const head = [column, 'Bookings', 'Interior bookings', 'Exterior bookings', 'Both', 'Revenue', 'Extra-room revenue', 'Add-on revenue'];
  const body = rows.map((r) => [r.label, r.bookings, r.interiorBookings, r.exteriorBookings, r.bothBookings, r.revenue.amount.toFixed(2), r.extraRoomRevenue.amount.toFixed(2), r.addOnRevenue.amount.toFixed(2)].map(String));
  return [head, ...body].map((l) => l.map(cell).join(',')).join('\n');
}

function download(csv: string) {
  const a = document.createElement('a');
  a.href = `data:text/csv;charset=utf-8,${encodeURIComponent(csv)}`;
  a.download = 'package-report.csv';
  a.click();
}

/** SCR-039 Reports by package (states: default, empty, loading, forbidden/error). Totals reconcile to the headline revenue and bookings (AC-097). */
export function ReportPackages({ api = defaultApi, now, onExport = download }: { api?: PackageReportsApi; now?: Date; onExport?: (csv: string) => void }) {
  const [groupBy, setGroupBy] = useState<GroupBy>('package');
  const [range, setRange] = useState('30');
  const dates = rangeDates(range, now ?? new Date());
  const [state] = usePage(() => api.get(groupBy, dates), `${groupBy}|${range}|${dates.from}|${dates.to}`);

  const shell = stateShell(state, 'Reports by package', 'Loading report...');
  if (shell) return shell;
  if (state.kind !== 'ok') return null;
  const d = state.value;
  const column = GROUPS.find((g) => g.id === groupBy)?.column ?? 'Package';

  if (d.empty) {
    return (
      <section data-state="empty" aria-label="Reports by package: empty state">
        <h1>Reports by package</h1>
        <div className="empty card">
          <h2>No package sales yet</h2>
          <p className="muted">Reports fill in as orders are confirmed.</p>
        </div>
      </section>
    );
  }

  return (
    <section data-state="default" aria-label="Reports by package: default state">
      <h1>Reports by package</h1>
      <div className="row between" style={{ marginBottom: '1rem' }}>
        <div className="chips" role="group" aria-label="Group by">
          {GROUPS.map((g) => (
            <button key={g.id} type="button" className="chip" aria-pressed={groupBy === g.id} onClick={() => setGroupBy(g.id)}>{g.label}</button>
          ))}
        </div>
        <span>
          <label className="small" htmlFor="rp-range">Range</label>{' '}
          <select id="rp-range" style={{ width: 'auto' }} value={range} onChange={(e) => setRange(e.target.value)}>
            {RANGES.map((r) => <option key={r.id} value={r.id}>{r.label}</option>)}
          </select>
        </span>
      </div>
      <p className="small muted">Scope: {d.scope}</p>
      <div className="table-wrap" role="region" aria-label="Revenue and bookings by package, part and tier" tabIndex={0}>
        <table>
          <caption className="visually-hidden">Revenue and bookings by {column.toLowerCase()}</caption>
          <thead>
            <tr>
              <th scope="col">{column}</th>
              <th scope="col">Interior bookings</th>
              <th scope="col">Exterior bookings</th>
              <th scope="col">Both</th>
              <th scope="col">Revenue</th>
              <th scope="col">Extra-room revenue</th>
              <th scope="col">Add-on revenue</th>
            </tr>
          </thead>
          <tbody>
            {d.rows.map((r) => (
              <tr key={r.key}>
                <th scope="row">{r.label}</th>
                <td>{r.interiorBookings}</td>
                <td>{r.exteriorBookings}</td>
                <td>{r.bothBookings}</td>
                <td>{dollars(r.revenue)}</td>
                <td>{dollars(r.extraRoomRevenue)}</td>
                <td>{dollars(r.addOnRevenue)}</td>
              </tr>
            ))}
          </tbody>
          <tfoot>
            <tr>
              <th scope="row">Total</th>
              <td>{d.totals.interiorBookings}</td>
              <td>{d.totals.exteriorBookings}</td>
              <td>{d.totals.bothBookings}</td>
              <td>{dollars(d.totals.revenue)}</td>
              <td>{dollars(d.totals.extraRoomRevenue)}</td>
              <td>{dollars(d.totals.addOnRevenue)}</td>
            </tr>
          </tfoot>
        </table>
      </div>
      <p className="small muted">
        {d.totals.bookings} bookings and {dollars(d.totals.revenue)} revenue
        {d.reconciles ? ' match the headline report.' : ` do not match the headline report (${d.headline.bookings} bookings, ${dollars(d.headline.revenue)}).`}{' '}
        Extra-room revenue and add-on revenue are included in revenue and shown separately.
      </p>
      <button className="btn secondary" type="button" onClick={() => onExport(toCsv(column, [...d.rows, d.totals]))}>Export CSV</button>
    </section>
  );
}
