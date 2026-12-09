import { useEffect, useId, useState, type FormEvent } from 'react';
import { Link } from 'react-router-dom';
import { call, type Guarded } from './PricingAdmin';

export interface AuditEntryDto {
  id: string;
  at: string;
  actor: string;
  area: string;
  action: string;
  before: string;
  after: string;
}

export interface AuditFilterValues {
  actor: string;
  from: string;
  to: string;
}

export interface AuditApi {
  load: (filter: AuditFilterValues) => Promise<Guarded<AuditEntryDto[]>>;
}

export const defaultApi: AuditApi = {
  load: async (f) => {
    const q = new URLSearchParams();
    if (f.actor.trim()) q.set('actor', f.actor.trim());
    if (f.from) q.set('from', f.from);
    if (f.to) q.set('to', f.to);
    const { status, json } = await call('GET', `/api/v1/admin/audit${q.size ? `?${q}` : ''}`);
    if (status === 403) return { kind: 'forbidden' };
    if (status === 401) return { kind: 'unauthenticated' };
    const entries = (json as { entries?: AuditEntryDto[] } | null)?.entries;
    if (status !== 200 || !Array.isArray(entries)) throw new Error(`Unexpected status ${status}`);
    return { kind: 'ok', value: entries };
  },
};

const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];

/** "2026-12-08T14:05:00Z" -> "Dec 8, 14:05" (UTC). */
export function stamp(iso: string): string {
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return iso;
  return `${MONTHS[d.getUTCMonth()]} ${d.getUTCDate()}, ${String(d.getUTCHours()).padStart(2, '0')}:${String(d.getUTCMinutes()).padStart(2, '0')}`;
}

type State = { kind: 'loading' } | { kind: 'error' } | { kind: 'forbidden' } | { kind: 'unauthenticated' } | { kind: 'ok'; entries: AuditEntryDto[] };

/** SCR-060 Audit log (states: default, empty, forbidden, loading; plus error and the unauthenticated guard). */
export function AuditLog({ api = defaultApi }: { api?: AuditApi }) {
  const uid = useId();
  const [state, setState] = useState<State>({ kind: 'loading' });
  const [filter, setFilter] = useState<AuditFilterValues>({ actor: '', from: '', to: '' });

  const run = (f: AuditFilterValues) => {
    setState({ kind: 'loading' });
    return api
      .load(f)
      .then((r) => setState(r.kind === 'ok' ? { kind: 'ok', entries: r.value } : r))
      .catch(() => setState({ kind: 'error' }));
  };

  useEffect(() => {
    let cancelled = false;
    api
      .load({ actor: '', from: '', to: '' })
      .then((r) => !cancelled && setState(r.kind === 'ok' ? { kind: 'ok', entries: r.value } : r))
      .catch(() => !cancelled && setState({ kind: 'error' }));
    return () => {
      cancelled = true;
    };
  }, [api]);

  if (state.kind === 'loading') {
    return (
      <section data-state="loading" aria-label="Audit log: loading state">
        <div role="status" aria-live="polite" aria-busy="true">
          <p className="muted">Loading audit log...</p>
          <div className="skeleton" style={{ height: 28, width: '60%' }} />
          <div className="skeleton" style={{ height: 120 }} />
          <div className="skeleton" style={{ height: 18, width: '80%' }} />
          <div className="skeleton" style={{ height: 18, width: '50%' }} />
        </div>
      </section>
    );
  }

  if (state.kind === 'forbidden') {
    return (
      <section data-state="forbidden" aria-label="Audit log: forbidden state">
        <div className="empty">
          <h1>Not permitted (403)</h1>
          <p className="muted">Only admins can read the audit log.</p>
        </div>
      </section>
    );
  }

  if (state.kind === 'unauthenticated' || state.kind === 'error') {
    return (
      <section data-state="error" aria-label="Audit log: error state">
        <h1>Audit log</h1>
        <div className="alert error" role="alert">
          {state.kind === 'unauthenticated' ? (
            <div>Sign in to read the audit log. <Link to="/staff/signin">Staff sign-in</Link></div>
          ) : (
            <div><strong>Something went wrong.</strong> Could not load the audit log.</div>
          )}
        </div>
      </section>
    );
  }

  const submit = (e: FormEvent) => {
    e.preventDefault();
    void run(filter);
  };

  const filters = (
    <form className="card flat row" style={{ marginBottom: '1rem' }} onSubmit={submit} aria-label="Audit filters">
      <div className="field">
        <label htmlFor={`${uid}-actor`}>Actor</label>
        <input id={`${uid}-actor`} value={filter.actor} onChange={(e) => setFilter({ ...filter, actor: e.target.value })} />
      </div>
      <div className="field">
        <label htmlFor={`${uid}-from`}>From</label>
        <input id={`${uid}-from`} type="date" value={filter.from} onChange={(e) => setFilter({ ...filter, from: e.target.value })} />
      </div>
      <div className="field">
        <label htmlFor={`${uid}-to`}>To</label>
        <input id={`${uid}-to`} type="date" value={filter.to} onChange={(e) => setFilter({ ...filter, to: e.target.value })} />
      </div>
      <button className="btn secondary" type="submit">Filter</button>
    </form>
  );

  const scope = (
    <div className="row between card flat" style={{ marginBottom: '1rem' }}>
      <span className="small">Scope: <strong>All locations</strong> - signed in as Central Admin</span>
    </div>
  );

  if (state.entries.length === 0) {
    return (
      <section data-state="empty" aria-label="Audit log: empty state">
        <h1>Audit log</h1>
        {filters}
        <div className="empty">
          <h2>No entries for these filters</h2>
          <p className="muted">Change the actor or date filter.</p>
        </div>
      </section>
    );
  }

  return (
    <section data-state="default" aria-label="Audit log: default state">
      <h1>Audit log</h1>
      {scope}
      {filters}
      <div className="table-wrap" role="region" aria-label="Recent changes" tabIndex={0}>
        <table>
          <caption>Recent changes</caption>
          <thead>
            <tr>
              <th scope="col">Time</th>
              <th scope="col">Actor</th>
              <th scope="col">Action</th>
              <th scope="col">Before</th>
              <th scope="col">After</th>
            </tr>
          </thead>
          <tbody>
            {state.entries.map((e) => (
              <tr key={e.id}>
                <td><time dateTime={e.at}>{stamp(e.at)}</time></td>
                <td>{e.actor}</td>
                <td>{e.action}</td>
                <td>{e.before || '-'}</td>
                <td>{e.after || '-'}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </section>
  );
}
