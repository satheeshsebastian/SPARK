import { useState, type FormEvent } from 'react';
import { call, shortDate, staffSession, type CapacityGridDto, type Result } from './operationsApi';
import { stateShell, usePage } from './operationsShell';

export interface CapacityApi {
  load: () => Promise<Result<CapacityGridDto[]>>;
  save: (locationId: string, postalCode: string, date: string, capacity: number) => Promise<Result<CapacityGridDto>>;
}

export const defaultApi: CapacityApi = {
  load: async () => {
    let ids = staffSession().locationIds ?? [];
    if (ids.length === 0) {
      const l = await call<{ items: { id: string }[] }>('GET', '/api/v1/admin/locations');
      if (l.kind !== 'ok') return l;
      ids = l.value.items.map((x) => x.id);
    }
    const grids: CapacityGridDto[] = [];
    for (const id of ids) {
      const g = await call<CapacityGridDto>('GET', `/api/v1/staff/capacity?locationId=${encodeURIComponent(id)}`);
      if (g.kind !== 'ok') return g;
      grids.push(g.value);
    }
    return { kind: 'ok', value: grids };
  },
  save: (locationId, postalCode, date, capacity) => call('PUT', '/api/v1/staff/capacity', { locationId, postalCode, date, capacity }),
};

/** SCR-048 Capacity and service areas (states: default, full, empty, loading, forbidden/error). Setting capacity below existing bookings is rejected (AC-090). */
export function Capacity({ api = defaultApi }: { api?: CapacityApi }) {
  const [state, , replace] = usePage(() => api.load(), 'c');
  const [grids, setGrids] = useState<Record<string, CapacityGridDto>>({});
  const [locationId, setLocationId] = useState('');
  const [zip, setZip] = useState('');
  const [date, setDate] = useState('');
  const [visits, setVisits] = useState('');
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [message, setMessage] = useState<{ kind: 'success' | 'error'; text: string } | null>(null);
  const [busy, setBusy] = useState(false);

  const shell = stateShell(state, 'Capacity and service areas', 'Loading capacity...');
  if (shell) return shell;
  if (state.kind !== 'ok') return null;

  const list = state.value.map((g) => grids[g.locationId] ?? g);
  const current = list.find((g) => g.locationId === locationId) ?? list[0];
  const zips = current?.rows.map((r) => r.postalCode) ?? [];
  const full = current?.rows.flatMap((r) => r.cells.filter((c) => c.full).map((c) => ({ zip: r.postalCode, date: c.date }))) ?? [];

  const onSubmit = async (e: FormEvent) => {
    e.preventDefault();
    if (!current) return;
    const postalCode = zip || zips[0] || '';
    setMessage(null);
    setErrors({});
    setBusy(true);
    try {
      const r = await api.save(current.locationId, postalCode, date, Number(visits));
      if (r.kind === 'ok') {
        setGrids({ ...grids, [current.locationId]: r.value });
        replace(state.value.map((g) => (g.locationId === current.locationId ? r.value : g)));
        setMessage({ kind: 'success', text: `Capacity saved for ${current.locationName} ${postalCode} on ${date ? shortDate(date) : ''}.` });
      } else if (r.kind === 'invalid') setErrors(r.errors);
      else if (r.kind === 'rule') setMessage({ kind: 'error', text: r.message || 'Capacity cannot be lower than the visits already booked.' });
      else if (r.kind === 'forbidden') setMessage({ kind: 'error', text: 'Not permitted. You cannot change capacity for this location.' });
      else setMessage({ kind: 'error', text: 'We could not save capacity. Please try again.' });
    } catch {
      setMessage({ kind: 'error', text: 'We could not save capacity. Please try again.' });
    } finally {
      setBusy(false);
    }
  };

  const view = !current || zips.length === 0 ? 'empty' : full.length > 0 ? 'full' : 'default';

  return (
    <section data-state={view} aria-label={`Capacity and service areas: ${view} state`}>
      <h1>Capacity and service areas</h1>
      {message && <div className={`alert ${message.kind}`} role={message.kind === 'error' ? 'alert' : 'status'}>{message.text}</div>}
      {full.length > 0 && current && (
        <div className="alert warning" role="status">
          {full.map((f) => `${current.locationName} ${f.zip} is full on ${shortDate(f.date)}.`).join(' ')} A new booking is blocked and the customer is offered another date.
        </div>
      )}
      {!current || zips.length === 0 ? (
        <div className="empty">
          <h2>No service areas yet</h2>
          <p className="muted">A Central Admin adds locations and ZIP codes first.</p>
        </div>
      ) : (
        <>
          {list.length > 1 && (
            <div className="field">
              <label htmlFor="c-loc">Location</label>
              <select id="c-loc" value={current.locationId} onChange={(e) => { setLocationId(e.target.value); setZip(''); }}>
                {list.map((g) => <option key={g.locationId} value={g.locationId}>{g.locationName}</option>)}
              </select>
            </div>
          )}
          <div className="table-wrap" role="region" aria-label="Capacity" tabIndex={0}>
            <table>
              <caption>Capacity by service area and date (visits)</caption>
              <thead>
                <tr>
                  <th scope="col">Service area</th>
                  {current.rows[0].cells.map((c) => <th key={c.date} scope="col" className="num">{shortDate(c.date)}</th>)}
                </tr>
              </thead>
              <tbody>
                {current.rows.map((r) => (
                  <tr key={r.postalCode}>
                    <th scope="row">{current.locationName} {r.postalCode}</th>
                    {r.cells.map((c) => (
                      <td key={c.date} className="num">{c.booked} / {c.capacity}{c.full && <> <span className="tag danger">full</span></>}</td>
                    ))}
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <div className="card" style={{ marginTop: '1.5rem', maxWidth: 680 }}>
            <h2>Set capacity</h2>
            <form onSubmit={onSubmit} noValidate>
              <div className="field">
                <label htmlFor="c-zip">Service area</label>
                <select id="c-zip" value={zip || zips[0]} onChange={(e) => setZip(e.target.value)}>
                  {zips.map((z) => <option key={z} value={z}>{current.locationName} {z}</option>)}
                </select>
              </div>
              <div className="field">
                <label htmlFor="c-date">Date</label>
                <input id="c-date" type="date" value={date} onChange={(e) => setDate(e.target.value)} aria-invalid={errors.date ? true : undefined} />
                {errors.date && <span className="error-text">{errors.date}</span>}
              </div>
              <div className="field">
                <label htmlFor="c-visits">Visits available</label>
                <input id="c-visits" type="number" min={0} value={visits} onChange={(e) => setVisits(e.target.value)} aria-invalid={errors.capacity ? true : undefined} />
                {errors.capacity && <span className="error-text">{errors.capacity}</span>}
              </div>
              <button className="btn" type="submit" disabled={busy}>Save capacity</button>
            </form>
          </div>
        </>
      )}
    </section>
  );
}
