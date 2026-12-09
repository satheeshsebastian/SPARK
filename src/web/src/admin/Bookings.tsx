import { useState } from 'react';
import { Link } from 'react-router-dom';
import { call, shortDate, STATUS_LABEL, type BookingDto, type Result } from './operationsApi';
import { stateShell, usePage } from './operationsShell';

export interface BookingsApi {
  list: (locationId?: string) => Promise<Result<BookingDto[]>>;
}

export const defaultApi: BookingsApi = {
  list: async (locationId) => {
    const r = await call<{ items: BookingDto[] }>('GET', `/api/v1/staff/bookings${locationId ? `?locationId=${encodeURIComponent(locationId)}` : ''}`);
    return r.kind === 'ok' ? { kind: 'ok', value: r.value.items } : r;
  },
};

/** SCR-041 Bookings (states: default, empty, loading, forbidden/error). Crew managers see masked contact data and no prices (AC-094). */
export function Bookings({ api = defaultApi }: { api?: BookingsApi }) {
  const [locationId, setLocationId] = useState('');
  const [state] = usePage(() => api.list(locationId || undefined), `${locationId}`);
  const [status, setStatus] = useState('');

  const shell = stateShell(state, 'Bookings', 'Loading bookings...');
  if (shell) return shell;
  if (state.kind !== 'ok') return null;

  const all = state.value;
  const locations = [...new Map(all.filter((b) => b.locationId).map((b) => [b.locationId as string, b.locationName ?? ''])).entries()];
  const rows = status ? all.filter((b) => b.status === status) : all;
  const masked = all.some((b) => b.customer.masked);

  return (
    <section data-state={rows.length === 0 ? 'empty' : 'default'} aria-label={`Bookings: ${rows.length === 0 ? 'empty' : 'default'} state`}>
      <h1>Bookings</h1>
      <div className="row between card flat" style={{ marginBottom: '1rem' }}>
        <span>
          <label className="small" htmlFor="b-loc">Location</label>{' '}
          <select id="b-loc" style={{ width: 'auto' }} value={locationId} onChange={(e) => setLocationId(e.target.value)}>
            <option value="">All my locations</option>
            {locations.map(([id, name]) => <option key={id} value={id}>{name}</option>)}
          </select>
        </span>
        <span>
          <label className="small" htmlFor="b-status">Status</label>{' '}
          <select id="b-status" style={{ width: 'auto' }} value={status} onChange={(e) => setStatus(e.target.value)}>
            <option value="">All</option>
            {Object.entries(STATUS_LABEL).map(([v, l]) => <option key={v} value={v}>{l}</option>)}
          </select>
        </span>
      </div>
      {masked && <p className="muted small">Contact details are masked for your role. Prices are hidden.</p>}
      {rows.length === 0 ? (
        <div className="empty">
          <h2>No bookings in this view</h2>
          <p className="muted">Change the date range or location filter.</p>
          <Link className="btn secondary" to="/admin/orders">Open an order</Link>
        </div>
      ) : (
        <div className="table-wrap" role="region" aria-label="Bookings" tabIndex={0}>
          <table>
            <caption>Bookings</caption>
            <thead>
              <tr>
                <th scope="col">Order</th>
                <th scope="col">Home</th>
                <th scope="col">Package and scope</th>
                <th scope="col">Date</th>
                <th scope="col">Crew</th>
                <th scope="col">Status</th>
              </tr>
            </thead>
            <tbody>
              {rows.map((b) => (
                <tr key={b.orderId}>
                  <td><Link to={`/admin/orders/${b.orderId}`}>{b.orderNumber}</Link></td>
                  <td>{b.home}<br /><span className="muted small">{b.customer.name} - {b.address}</span></td>
                  <td>{b.packageAndScope}</td>
                  <td>{b.serviceDate ? shortDate(b.serviceDate) : ''}</td>
                  <td>{b.locationName ?? 'Unassigned'}</td>
                  <td><span className={`tag ${b.status === 'COMPLETED' ? 'success' : b.status === 'IN_PROGRESS' ? 'info' : ''}`}>{STATUS_LABEL[b.status] ?? b.status}</span></td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  );
}
