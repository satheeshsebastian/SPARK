import { useState } from 'react';
import { Link } from 'react-router-dom';
import { call, dollars, type Money, type Result } from './operationsApi';
import { stateShell, usePage } from './operationsShell';

export interface ReportRowDto {
  key: string;
  label: string;
  revenue: Money;
  bookings: number;
  gross: Money;
  refunds: Money;
}

export interface RevenueReportDto {
  from: string;
  to: string;
  scope: string;
  empty: boolean;
  revenue: Money;
  gross: Money;
  refunds: Money;
  bookings: number;
  orders: number;
  averageOrder: Money;
  byLocation: ReportRowDto[];
  bySeason: ReportRowDto[];
  discounts: { name: string; uses: number; amount: Money }[];
  giftRedemptions: { locationId: string | null; locationName: string; redemptions: number }[];
  loyalty: { earnedPoints: number; redeemedPoints: number; reversedPoints: number; restoredPoints: number; entries: number };
}

export interface ReportQuery {
  from: string;
  to: string;
  locationId?: string;
}

export interface ReportsApi {
  get: (q: ReportQuery) => Promise<Result<RevenueReportDto>>;
}

export const defaultApi: ReportsApi = {
  get: (q) =>
    call<RevenueReportDto>('GET', `/api/v1/staff/reports/revenue-bookings?from=${q.from}&to=${q.to}${q.locationId ? `&locationId=${encodeURIComponent(q.locationId)}` : ''}`),
};

export interface RangeOption {
  id: string;
  label: string;
}

export const RANGES: RangeOption[] = [
  { id: '30', label: 'Last 30 days' },
  { id: '90', label: 'Last 90 days' },
  { id: 'year', label: 'This year' },
];

const iso = (d: Date) => d.toISOString().slice(0, 10);

/** The inclusive from/to dates (UTC) of a range option as of `now`. */
export function rangeDates(id: string, now: Date): { from: string; to: string } {
  const to = iso(now);
  if (id === 'year') return { from: `${now.getUTCFullYear()}-01-01`, to };
  const days = id === '90' ? 90 : 30;
  return { from: iso(new Date(now.getTime() - (days - 1) * 86_400_000)), to };
}

export function RangeBar({ scope, range, onRange, locations, locationId, onLocation }: {
  scope: string;
  range: string;
  onRange: (id: string) => void;
  locations: [string, string][];
  locationId: string;
  onLocation: (id: string) => void;
}) {
  return (
    <div className="row between card flat" style={{ marginBottom: '1rem' }}>
      <span className="small">Scope: <strong>{scope}</strong></span>
      <span>
        {locations.length > 1 && (
          <>
            <label className="small" htmlFor="rp-loc">Location</label>{' '}
            <select id="rp-loc" style={{ width: 'auto' }} value={locationId} onChange={(e) => onLocation(e.target.value)}>
              <option value="">All locations</option>
              {locations.map(([id, name]) => <option key={id} value={id}>{name}</option>)}
            </select>{' '}
          </>
        )}
        <label className="small" htmlFor="rp-range">Range</label>{' '}
        <select id="rp-range" style={{ width: 'auto' }} value={range} onChange={(e) => onRange(e.target.value)}>
          {RANGES.map((r) => <option key={r.id} value={r.id}>{r.label}</option>)}
        </select>
      </span>
    </div>
  );
}

/** SCR-038 Reports: revenue and bookings (states: default, empty, loading, forbidden/error). Revenue is net of refunds; crew managers are refused (403). */
export function Reports({ api = defaultApi, now }: { api?: ReportsApi; now?: Date }) {
  const [range, setRange] = useState('30');
  const [locationId, setLocationId] = useState('');
  const [known, setKnown] = useState<[string, string][]>([]);
  const dates = rangeDates(range, now ?? new Date());
  const [state] = usePage(async () => {
    const r = await api.get({ ...dates, locationId: locationId || undefined });
    if (r.kind === 'ok' && !locationId) setKnown(r.value.byLocation.filter((l) => l.key !== 'unassigned').map((l) => [l.key, l.label]));
    return r;
  }, `${range}|${locationId}|${dates.from}|${dates.to}`);

  const shell = stateShell(state, 'Reports: revenue and bookings', 'Loading report...');
  if (shell) return shell;
  if (state.kind !== 'ok') return null;
  const d = state.value;

  const bar = <RangeBar scope={d.scope} range={range} onRange={setRange} locations={known} locationId={locationId} onLocation={setLocationId} />;
  if (d.empty) {
    return (
      <section data-state="empty" aria-label="Reports: empty state">
        <h1>Reports: revenue and bookings</h1>
        {bar}
        <div className="empty card">
          <h2>No data for this range</h2>
          <p className="muted">Pick a wider date range.</p>
        </div>
      </section>
    );
  }

  return (
    <section data-state="default" aria-label="Reports: default state">
      <h1>Reports: revenue and bookings</h1>
      {bar}
      <div className="grid cols-3">
        <div className="card kpi"><span className="small muted">Revenue</span><strong className="price">{dollars(d.revenue)}</strong></div>
        <div className="card kpi"><span className="small muted">Bookings</span><strong>{d.bookings}</strong></div>
        <div className="card kpi"><span className="small muted">Average order</span><strong>{dollars(d.averageOrder)}</strong></div>
      </div>
      <p className="small muted">Revenue is net of refunds: {dollars(d.gross)} sold, {dollars(d.refunds)} refunded.</p>
      <Breakdown title="Revenue and bookings by location" first="Location" rows={d.byLocation} />
      <Breakdown title="Revenue and bookings by season" first="Season" rows={d.bySeason} />
      <div className="table-wrap" role="region" aria-label="Discount usage" tabIndex={0}>
        <table>
          <caption>Discount usage</caption>
          <thead><tr><th scope="col">Discount</th><th scope="col">Uses</th><th scope="col">Amount</th></tr></thead>
          <tbody>
            {d.discounts.length === 0 && <tr><td colSpan={3} className="muted">No discounts used in this range.</td></tr>}
            {d.discounts.map((x) => <tr key={x.name}><th scope="row">{x.name}</th><td>{x.uses}</td><td>{dollars(x.amount)}</td></tr>)}
          </tbody>
        </table>
      </div>
      <div className="table-wrap" role="region" aria-label="Gift redemptions" tabIndex={0}>
        <table>
          <caption>Gift redemptions</caption>
          <thead><tr><th scope="col">Location</th><th scope="col">Redemptions</th></tr></thead>
          <tbody>
            {d.giftRedemptions.length === 0 && <tr><td colSpan={2} className="muted">No gifts redeemed in this range.</td></tr>}
            {d.giftRedemptions.map((g) => <tr key={g.locationId ?? g.locationName}><th scope="row">{g.locationName}</th><td>{g.redemptions}</td></tr>)}
          </tbody>
        </table>
      </div>
      <div className="table-wrap" role="region" aria-label="Loyalty activity" tabIndex={0}>
        <table>
          <caption>Loyalty activity</caption>
          <thead><tr><th scope="col">Earned</th><th scope="col">Redeemed</th><th scope="col">Reversed by refunds</th><th scope="col">Restored</th></tr></thead>
          <tbody>
            <tr><td>{d.loyalty.earnedPoints} pts</td><td>{d.loyalty.redeemedPoints} pts</td><td>{d.loyalty.reversedPoints} pts</td><td>{d.loyalty.restoredPoints} pts</td></tr>
          </tbody>
        </table>
      </div>
      <p><Link to="/admin/reports/packages">Reports by package</Link> &middot; <Link to="/admin/packages">Manage packages</Link></p>
    </section>
  );
}

function Breakdown({ title, first, rows }: { title: string; first: string; rows: ReportRowDto[] }) {
  return (
    <div className="table-wrap" role="region" aria-label={title} tabIndex={0}>
      <table>
        <caption className="visually-hidden">{title}</caption>
        <thead><tr><th scope="col">{first}</th><th scope="col">Revenue</th><th scope="col">Bookings</th></tr></thead>
        <tbody>
          {rows.map((r) => <tr key={r.key}><th scope="row">{r.label}</th><td>{dollars(r.revenue)}</td><td>{r.bookings}</td></tr>)}
        </tbody>
      </table>
    </div>
  );
}
