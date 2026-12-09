import { useCallback, useEffect, useState } from 'react';
import { Link, Navigate } from 'react-router-dom';
import { Field } from '../components/Field';
import { Home, defaultApi as homesApi, getSelectedHomeId, selectHome } from './Homes';
import { CatalogEntry, COLLECTIONS, defaultPackagesApi } from './Packages';
import { LoadingState, UnauthorizedError, authHeaders, sessionCredential } from './Profile';

export interface SeasonInfo {
  collection: string;
  year: number;
  bookingOpens: string;
  bookingCloses: string;
  /** upcoming, open or closed. */
  availability: string;
  /** AC-032: only seasons inside an open booking window are selectable. */
  selectable: boolean;
}

export interface PlanLineData {
  id: string;
  homeId: string;
  season: string;
  year: number;
  packageId: string;
  packageName: string;
}

export interface Selection {
  season: string;
  year: number;
  packageId: string;
}

export type AddResult = { status: 'ok'; lines: PlanLineData[] } | { status: 'rejected'; message: string };

export interface PlanBuilderApi {
  listHomes: () => Promise<Home[]>;
  seasons: () => Promise<SeasonInfo[]>;
  /** Published packages of the collection that are inside their booking window. */
  packages: (collection: string) => Promise<CatalogEntry[]>;
  listLines: (planId: string) => Promise<PlanLineData[]>;
  addLines: (planId: string, homeId: string, selections: Selection[]) => Promise<AddResult>;
  removeLine: (planId: string, lineId: string) => Promise<void>;
}

const planUrl = (planId: string) => `/api/v1/me/plans/${encodeURIComponent(planId)}/lines`;

export const defaultPlanBuilderApi: PlanBuilderApi = {
  listHomes: () => homesApi.list(),
  async seasons() {
    const res = await fetch('/api/v1/seasons');
    if (!res.ok) throw new Error('Could not load seasons');
    return ((await res.json()) as { seasons: SeasonInfo[] }).seasons;
  },
  async packages(collection) {
    return (await defaultPackagesApi.list({ season: collection })).packages;
  },
  async listLines(planId) {
    const res = await fetch(planUrl(planId), { headers: authHeaders() });
    if (res.status === 401) throw new UnauthorizedError();
    if (!res.ok) throw new Error('Could not load plan');
    return ((await res.json()) as { lines: PlanLineData[] }).lines;
  },
  async addLines(planId, homeId, selections) {
    const res = await fetch(planUrl(planId), {
      method: 'POST',
      headers: authHeaders({ 'Content-Type': 'application/json' }),
      body: JSON.stringify({ homeId, selections }),
    });
    if (res.status === 401) throw new UnauthorizedError();
    if (res.status === 201) return { status: 'ok', lines: ((await res.json()) as { lines: PlanLineData[] }).lines };
    if (res.status === 404 || res.status === 409 || res.status === 422 || res.status === 400) {
      const b = (await res.json().catch(() => ({}))) as { message?: string };
      return { status: 'rejected', message: b.message ?? 'We could not add those seasons.' };
    }
    throw new Error('Could not add seasons');
  },
  async removeLine(planId, lineId) {
    const res = await fetch(`${planUrl(planId)}/${encodeURIComponent(lineId)}`, { method: 'DELETE', headers: authHeaders() });
    if (res.status === 401) throw new UnauthorizedError();
    if (!res.ok && res.status !== 404) throw new Error('Could not remove line');
  },
};

const PLAN_KEY = 'spark.planId';

/** The customer's current plan id; created once per browser session. */
export function currentPlanId(): string {
  let id = sessionStorage.getItem(PLAN_KEY);
  if (!id) {
    id = crypto.randomUUID();
    sessionStorage.setItem(PLAN_KEY, id);
  }
  return id;
}

function formatDate(iso: string): string {
  const [y, m, d] = iso.split('-').map(Number);
  return new Date(Date.UTC(y, m - 1, d)).toLocaleDateString('en-US', { month: 'short', day: 'numeric', year: 'numeric', timeZone: 'UTC' });
}

const keyOf = (s: { collection: string; year: number }) => `${s.collection}-${s.year}`;
const homeLabel = (h: Home) => `${h.nickname ?? h.street} - ${h.street}, ${h.city} ${h.state}`;

type View = 'loading' | 'ready' | 'error';

/** SCR-012 Seasonal plan builder (states: default, empty, error). AC-032, AC-033, AC-034. */
export function PlanBuilder({ api = defaultPlanBuilderApi }: { api?: PlanBuilderApi }) {
  const [signedOut, setSignedOut] = useState(sessionCredential() === null);
  const [view, setView] = useState<View>('loading');
  const [attempt, setAttempt] = useState(0);
  const [planId] = useState(currentPlanId);
  const [homes, setHomes] = useState<Home[]>([]);
  const [homeId, setHomeId] = useState('');
  const [seasons, setSeasons] = useState<SeasonInfo[]>([]);
  const [lines, setLines] = useState<PlanLineData[]>([]);
  const [picked, setPicked] = useState<Record<string, string>>({}); // season key -> package id ('' while unchosen)
  const [options, setOptions] = useState<Record<string, CatalogEntry[] | 'loading' | 'failed'>>({}); // collection -> packages
  const [message, setMessage] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const fail = useCallback((e: unknown, fallback: () => void) => {
    if (e instanceof UnauthorizedError) setSignedOut(true);
    else fallback();
  }, []);

  useEffect(() => {
    if (signedOut) return;
    let cancelled = false;
    Promise.all([api.listHomes(), api.seasons(), api.listLines(planId)]).then(
      ([h, s, l]) => {
        if (cancelled) return;
        setHomes(h);
        setSeasons(s);
        setLines(l);
        const wanted = getSelectedHomeId();
        setHomeId((h.find((x) => x.id === wanted) ?? h[0])?.id ?? '');
        setView('ready');
      },
      (e: unknown) => {
        if (!cancelled) fail(e, () => setView('error'));
      },
    );
    return () => {
      cancelled = true;
    };
  }, [api, planId, signedOut, attempt, fail]);

  const loadOptions = useCallback(
    (collection: string) => {
      setOptions((o) => (o[collection] ? o : { ...o, [collection]: 'loading' }));
      api.packages(collection).then(
        (list) => setOptions((o) => ({ ...o, [collection]: list.filter((p) => p.collection === collection) })),
        () => setOptions((o) => ({ ...o, [collection]: 'failed' })),
      );
    },
    [api],
  );

  if (signedOut) return <Navigate to="/signin" replace />;
  if (view === 'loading') return <LoadingState label="Plan builder: loading state" text="Loading your plan..." />;
  if (view === 'error') {
    return (
      <section aria-label="Plan builder: error state">
        <div className="alert error" role="alert">
          <div>
            <strong>Something went wrong.</strong> We could not load the plan builder.{' '}
            <button type="button" className="btn small secondary" onClick={() => { setView('loading'); setAttempt((n) => n + 1); }}>Try again</button>
          </div>
        </div>
      </section>
    );
  }

  const homeLines = lines.filter((l) => l.homeId === homeId);
  const taken = new Set(homeLines.map((l) => `${l.season}-${l.year}`));
  const chosen = Object.keys(picked);
  const ready = chosen.length > 0 && chosen.every((k) => picked[k]);

  function toggle(s: SeasonInfo) {
    const k = keyOf(s);
    setMessage(null);
    setPicked((p) => {
      if (k in p) return Object.fromEntries(Object.entries(p).filter(([key]) => key !== k));
      return { ...p, [k]: '' };
    });
    if (!(k in picked)) loadOptions(s.collection);
  }

  async function add() {
    setBusy(true);
    setMessage(null);
    try {
      const selections: Selection[] = chosen.map((k) => {
        const s = seasons.find((x) => keyOf(x) === k)!;
        return { season: s.collection, year: s.year, packageId: picked[k] };
      });
      const r = await api.addLines(planId, homeId, selections);
      if (r.status === 'ok') {
        setLines((l) => [...l, ...r.lines]);
        setPicked({});
      } else setMessage(r.message);
    } catch (e) {
      fail(e, () => setMessage('Something went wrong. Please try again.'));
    } finally {
      setBusy(false);
    }
  }

  async function remove(line: PlanLineData) {
    setMessage(null);
    try {
      await api.removeLine(planId, line.id);
      setLines((l) => l.filter((x) => x.id !== line.id));
    } catch (e) {
      fail(e, () => setMessage('Something went wrong. The line was not removed.'));
    }
  }

  const sectionLabel = lines.length === 0 ? 'Plan builder: empty state' : 'Plan builder: default state';

  return (
    <section aria-label={sectionLabel}>
      <h1>Seasonal plan builder</h1>
      <p className="muted">Choose a home, then a package for each season and year. Multi-season, multi-year and multi-home plans are supported.</p>
      {message && (
        <div className="alert error" role="alert" aria-label="Plan builder: error state">
          <div>
            <strong>Something went wrong.</strong> {message} <Link className="btn small" to="/packages">Choose another</Link>
          </div>
        </div>
      )}
      <div className="layout-2">
        <div className="stack">
          {homes.length === 0 ? (
            <div className="card">
              <p className="muted">Add a home so we can build a plan for it.</p>
              <Link className="btn" to="/account/homes">Add a home</Link>
            </div>
          ) : (
            <div className="card">
              <Field
                id="pb-home"
                label="Home"
                render={(aria) => (
                  <select {...aria} value={homeId} onChange={(e) => { setHomeId(e.target.value); selectHome(e.target.value); setPicked({}); setMessage(null); }}>
                    {homes.map((h) => (
                      <option key={h.id} value={h.id}>{homeLabel(h)}</option>
                    ))}
                  </select>
                )}
              />
            </div>
          )}

          {homeLines.length === 0 ? (
            <div className="empty card">
              <h2>Your plan is empty</h2>
              <p className="muted">Pick a package for a season to start.</p>
              <Link className="btn" to="/packages">Browse packages</Link>
            </div>
          ) : (
            <div className="table-wrap" role="region" aria-label="Plan lines" tabIndex={0}>
              <table>
                <caption className="visually-hidden">Plan lines</caption>
                <thead>
                  <tr>
                    <th scope="col">Season and year</th>
                    <th scope="col">Package</th>
                    <th scope="col">Actions</th>
                  </tr>
                </thead>
                <tbody>
                  {homeLines.map((l) => (
                    <tr key={l.id}>
                      <th scope="row">{l.season} {l.year}</th>
                      <td>{l.packageName}</td>
                      <td>
                        <Link to={`/packages/${l.packageId}`}>View package{' '}<span className="visually-hidden">{`for ${l.season} ${l.year}`}</span></Link>{' '}
                        <button type="button" className="btn small secondary" onClick={() => void remove(l)}>
                          Remove{' '}<span className="visually-hidden">{`${l.season} ${l.year}`}</span>
                        </button>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}

          {homes.length > 0 && (
            <form className="card" onSubmit={(e) => { e.preventDefault(); if (ready && !busy) void add(); }}>
              <h2>Add seasons</h2>
              {COLLECTIONS.map((collection) => {
                const rows = seasons.filter((s) => s.collection === collection).sort((a, b) => a.year - b.year);
                return (
                  <fieldset key={collection}>
                    <legend>{collection}</legend>
                    {rows.length === 0 && <p className="muted small">No booking window is scheduled yet.</p>}
                    {rows.map((s) => {
                      const k = keyOf(s);
                      const inPlan = taken.has(k);
                      const opts = options[collection];
                      const disabled = !s.selectable || inPlan;
                      return (
                        <div key={k} className="stack">
                          <label>
                            <input type="checkbox" checked={k in picked} disabled={disabled} onChange={() => toggle(s)} /> {collection} {s.year}
                            {!s.selectable && (
                              <span className="muted small">
                                {' '}
                                {s.availability === 'upcoming' ? `Opens ${formatDate(s.bookingOpens)}` : `Closed ${formatDate(s.bookingCloses)}`}
                              </span>
                            )}
                            {inPlan && <span className="muted small"> Already in your plan</span>}
                          </label>
                          {k in picked && (
                            <Field
                              id={`pkg-${k}`}
                              label={`Package for ${collection} ${s.year}`}
                              render={(aria) =>
                                opts === 'loading' || opts === undefined ? (
                                  <p className="muted small" role="status">Loading packages...</p>
                                ) : opts === 'failed' ? (
                                  <p className="error-text" role="alert">Packages could not be loaded.</p>
                                ) : opts.length === 0 ? (
                                  <p className="muted small">No {collection} packages are open for booking right now.</p>
                                ) : (
                                  <select {...aria} value={picked[k]} onChange={(e) => setPicked((p) => ({ ...p, [k]: e.target.value }))}>
                                    <option value="">Choose a package</option>
                                    {opts.map((p) => (
                                      <option key={p.id} value={p.id}>{p.name}</option>
                                    ))}
                                  </select>
                                )
                              }
                            />
                          )}
                        </div>
                      );
                    })}
                  </fieldset>
                );
              })}
              <div className="row">
                <button type="submit" className="btn" disabled={!ready || busy}>Add to plan</button>
                {chosen.length > 0 && !ready && <span className="muted small">Choose a package for every selected season.</span>}
              </div>
            </form>
          )}
        </div>
        <aside className="card">
          <h2>Plan summary</h2>
          <p className="price">{lines.length} {lines.length === 1 ? 'line' : 'lines'}</p>
          <p className="small muted">Prices appear once each season is configured. Multi-season and multi-year discounts stack up to the cap on the price summary.</p>
          {lines.length > 0 && <Link className="btn" to="/cart">Add plan to cart</Link>}
        </aside>
      </div>
    </section>
  );
}
