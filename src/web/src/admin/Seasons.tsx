import { useEffect, useId, useState, type FormEvent } from 'react';
import { Link } from 'react-router-dom';
import { STAFF_SESSION_KEY } from './StaffSignIn';

export interface SeasonDto {
  id: string;
  collection: string;
  year: number;
  bookingOpens: string;
  bookingCloses: string;
  serviceStart: string;
  serviceEnd: string;
}

export type LoadResult = { kind: 'ok'; seasons: SeasonDto[] } | { kind: 'forbidden' } | { kind: 'unauthenticated' };

export type SaveResult =
  | { kind: 'ok'; season: SeasonDto }
  | { kind: 'invalid'; errors: Record<string, string> }
  | { kind: 'duplicate' }
  | { kind: 'notfound' }
  | { kind: 'forbidden' }
  | { kind: 'unauthenticated' };

export interface SeasonsApi {
  load: () => Promise<LoadResult>;
  update: (season: SeasonDto, bookingOpens: string, bookingCloses: string) => Promise<SaveResult>;
}

function staffToken(): string | undefined {
  for (const key of [STAFF_SESSION_KEY, 'spark.session']) {
    try {
      const t = (JSON.parse(sessionStorage.getItem(key) ?? 'null') as { accessToken?: string } | null)?.accessToken;
      if (t) return t;
    } catch {
      /* ignore malformed storage */
    }
  }
  return undefined;
}

async function call(method: string, path: string, body?: unknown) {
  const token = staffToken();
  if (!token) return { status: 401, json: null as unknown };
  const res = await fetch(path, {
    method,
    headers: { Authorization: `Bearer ${token}`, Accept: 'application/json', ...(body ? { 'Content-Type': 'application/json' } : {}) },
    body: body ? JSON.stringify(body) : undefined,
  });
  let json: unknown;
  try {
    json = await res.json();
  } catch {
    json = null;
  }
  return { status: res.status, json };
}

export const defaultApi: SeasonsApi = {
  load: async () => {
    const { status, json } = await call('GET', '/api/v1/admin/seasons');
    if (status === 403) return { kind: 'forbidden' };
    if (status === 401) return { kind: 'unauthenticated' };
    const seasons = (json as { seasons?: SeasonDto[] } | null)?.seasons;
    if (status !== 200 || !Array.isArray(seasons)) throw new Error(`Unexpected status ${status}`);
    return { kind: 'ok', seasons };
  },
  update: async (s, bookingOpens, bookingCloses) => {
    const { status, json } = await call('PUT', `/api/v1/admin/seasons/${encodeURIComponent(s.id)}`, {
      collection: s.collection,
      year: s.year,
      bookingOpens,
      bookingCloses,
      serviceStart: s.serviceStart,
      serviceEnd: s.serviceEnd,
    });
    const j = (json ?? {}) as Record<string, unknown>;
    if (status === 200) return { kind: 'ok', season: json as SeasonDto };
    if (status === 400) return { kind: 'invalid', errors: (j.errors ?? {}) as Record<string, string> };
    if (status === 409) return { kind: 'duplicate' };
    if (status === 404) return { kind: 'notfound' };
    if (status === 403) return { kind: 'forbidden' };
    if (status === 401) return { kind: 'unauthenticated' };
    throw new Error(`Unexpected status ${status}`);
  },
};

const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];

/** "2027-03-01" -> { y: 2027, m: 'Mar', d: 1 } without any timezone conversion. */
function parts(iso: string) {
  const [y, m, d] = iso.split('-').map(Number);
  return { y, m: MONTHS[m - 1] ?? '', d };
}
const longDate = (iso: string) => {
  const p = parts(iso);
  return `${p.m} ${p.d}, ${p.y}`;
};
const shortDate = (iso: string) => {
  const p = parts(iso);
  return `${p.m} ${p.d}`;
};

type State = { kind: 'loading' } | { kind: 'error' } | LoadResult;

/** SCR-050 Seasons and booking windows (states: default, error; plus loading, empty and the forbidden/unauthenticated guards). */
export function Seasons({ api = defaultApi }: { api?: SeasonsApi }) {
  const uid = useId();
  const [state, setState] = useState<State>({ kind: 'loading' });
  const [selectedId, setSelectedId] = useState('');
  const [opens, setOpens] = useState('');
  const [closes, setCloses] = useState('');
  const [saving, setSaving] = useState(false);
  const [message, setMessage] = useState<{ kind: 'ok' | 'error'; text: string } | null>(null);

  const choose = (seasons: SeasonDto[], id: string) => {
    const s = seasons.find((x) => x.id === id);
    setSelectedId(id);
    setOpens(s?.bookingOpens ?? '');
    setCloses(s?.bookingCloses ?? '');
  };

  useEffect(() => {
    let cancelled = false;
    api
      .load()
      .then((r) => {
        if (cancelled) return;
        setState(r);
        if (r.kind === 'ok' && r.seasons[0]) choose(r.seasons, r.seasons[0].id);
      })
      .catch(() => !cancelled && setState({ kind: 'error' }));
    return () => {
      cancelled = true;
    };
  }, [api]);

  if (state.kind === 'loading') {
    return (
      <section data-state="loading" aria-label="Seasons and booking windows: loading state">
        <div role="status" aria-live="polite" aria-busy="true">
          <p className="muted">Loading seasons...</p>
          <div className="skeleton" style={{ height: 28, width: '60%' }} />
          <div className="skeleton" style={{ height: 120 }} />
        </div>
      </section>
    );
  }

  if (state.kind === 'forbidden') {
    return (
      <section data-state="forbidden" aria-label="Seasons and booking windows: forbidden state">
        <div className="empty">
          <h1>Not permitted (403)</h1>
          <p className="muted">Only a Central Admin can manage seasons and booking windows.</p>
        </div>
      </section>
    );
  }

  if (state.kind === 'unauthenticated' || state.kind === 'error') {
    return (
      <section data-state="error" aria-label="Seasons and booking windows: error state">
        <h1>Seasons and booking windows</h1>
        <div className="alert error" role="alert">
          {state.kind === 'unauthenticated' ? (
            <div>Sign in to manage seasons. <Link to="/staff/signin">Staff sign-in</Link></div>
          ) : (
            <div><strong>Something went wrong.</strong> Could not load seasons.</div>
          )}
        </div>
      </section>
    );
  }

  const { seasons } = state;
  const selected = seasons.find((s) => s.id === selectedId);

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    if (!selected || saving) return;
    setMessage(null);
    if (!opens || !closes) {
      setMessage({ kind: 'error', text: 'Enter both booking dates.' });
      return;
    }
    if (closes <= opens) {
      setMessage({ kind: 'error', text: 'Booking closes must be after it opens.' });
      return;
    }
    setSaving(true);
    try {
      const r = await api.update(selected, opens, closes);
      if (r.kind === 'ok') {
        setState({ kind: 'ok', seasons: seasons.map((s) => (s.id === r.season.id ? r.season : s)) });
        setMessage({
          kind: 'ok',
          text: `Saved. The storefront now shows ${r.season.collection} ${r.season.year} as selectable from ${shortDate(r.season.bookingOpens)}.`,
        });
      } else if (r.kind === 'invalid') {
        setMessage({ kind: 'error', text: Object.values(r.errors)[0] ?? 'Check the booking dates.' });
      } else if (r.kind === 'forbidden') {
        setMessage({ kind: 'error', text: 'You do not have permission to change booking windows.' });
      } else if (r.kind === 'unauthenticated') {
        setMessage({ kind: 'error', text: 'Your session has expired. Sign in again.' });
      } else {
        setMessage({ kind: 'error', text: 'This season could not be saved. Reload and try again.' });
      }
    } catch {
      setMessage({ kind: 'error', text: 'Something went wrong. Could not save the booking window.' });
    } finally {
      setSaving(false);
    }
  };

  return (
    <section data-state="default" aria-label="Seasons and booking windows: default state">
      <h1>Seasons and booking windows</h1>
      <div className="row between card flat" style={{ marginBottom: '1rem' }}>
        <span className="small">Scope: <strong>All locations</strong> - signed in as Central Admin</span>
      </div>
      {seasons.length === 0 ? (
        <div className="empty card">
          <h2>No seasons yet</h2>
          <p className="muted">Seasons appear here once they are created.</p>
        </div>
      ) : (
        <>
          <div className="table-wrap" role="region" aria-label="Collections" tabIndex={0}>
            <table>
              <caption>Collections</caption>
              <thead>
                <tr>
                  <th scope="col">Season</th>
                  <th scope="col">Year</th>
                  <th scope="col">Booking opens</th>
                  <th scope="col">Booking closes</th>
                  <th scope="col">Service window</th>
                </tr>
              </thead>
              <tbody>
                {seasons.map((s) => (
                  <tr key={s.id}>
                    <td>{s.collection}</td>
                    <td>{s.year}</td>
                    <td>{longDate(s.bookingOpens)}</td>
                    <td>{longDate(s.bookingCloses)}</td>
                    <td>{shortDate(s.serviceStart)} - {shortDate(s.serviceEnd)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <form className="card" style={{ marginTop: '1rem', maxWidth: 520 }} onSubmit={submit} noValidate>
            <div className="field">
              <label htmlFor={`${uid}-s`}>Season</label>
              <select id={`${uid}-s`} name="sn-s" value={selectedId} onChange={(e) => choose(seasons, e.target.value)}>
                {seasons.map((s) => (
                  <option key={s.id} value={s.id}>{s.collection} {s.year}</option>
                ))}
              </select>
            </div>
            <div className="field">
              <label htmlFor={`${uid}-o`}>Booking opens</label>
              <input id={`${uid}-o`} name="sn-o" type="date" value={opens} onChange={(e) => setOpens(e.target.value)} />
            </div>
            <div className="field">
              <label htmlFor={`${uid}-c`}>Booking closes</label>
              <input id={`${uid}-c`} name="sn-c" type="date" value={closes} onChange={(e) => setCloses(e.target.value)} />
            </div>
            <button className="btn" type="submit" disabled={saving}>{saving ? 'Saving...' : 'Save window'}</button>
          </form>
          {message?.kind === 'ok' && (
            <div id="sn-ok" tabIndex={-1}>
              <div className="alert success" role="status">{message.text}</div>
            </div>
          )}
          {message?.kind === 'error' && <div className="alert error" role="alert" style={{ marginTop: '1rem' }}>{message.text}</div>}
        </>
      )}
    </section>
  );
}
