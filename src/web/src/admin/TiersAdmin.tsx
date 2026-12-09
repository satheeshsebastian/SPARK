import { useEffect, useId, useState, type FormEvent } from 'react';
import { Link } from 'react-router-dom';
import { STAFF_SESSION_KEY } from './StaffSignIn';

export interface TierDto {
  id: string;
  code: string;
  name: string;
  description: string | null;
  qualityRules: string | null;
  version: number;
}

export interface RoomTypeDto {
  id: string;
  name: string;
  active: boolean;
  version: number;
}

export type AreaKind = 'room-types' | 'exterior-areas';

export interface TiersData {
  tiers: TierDto[];
  roomTypes: RoomTypeDto[];
  exteriorAreas: RoomTypeDto[];
}

export type LoadResult = ({ kind: 'ok' } & TiersData) | { kind: 'forbidden' } | { kind: 'unauthenticated' };

export type Saved<T> =
  | { kind: 'ok'; value: T }
  | { kind: 'invalid'; errors: Record<string, string> }
  | { kind: 'duplicate' }
  | { kind: 'inUse'; packages: { id: string; name: string }[] }
  | { kind: 'notfound' }
  | { kind: 'forbidden' }
  | { kind: 'unauthenticated' };

export interface TierInput {
  name: string;
  description: string;
  qualityRules: string;
}

export interface TiersApi {
  load: () => Promise<LoadResult>;
  updateTier: (id: string, input: TierInput) => Promise<Saved<TierDto>>;
  createArea: (kind: AreaKind, name: string) => Promise<Saved<RoomTypeDto>>;
  updateArea: (kind: AreaKind, id: string, input: { name: string; active: boolean }) => Promise<Saved<RoomTypeDto>>;
}

export function staffToken(): string | undefined {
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

/** Authenticated JSON call; without a staff session it resolves 401 locally. */
export async function call(method: string, path: string, body?: unknown) {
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

/** Maps the shared write statuses of the packages contract. */
export async function toSaved<T>(method: string, path: string, body: unknown): Promise<Saved<T>> {
  const { status, json } = await call(method, path, body);
  const j = (json ?? {}) as Record<string, unknown>;
  if (status === 200 || status === 201) return { kind: 'ok', value: json as T };
  if (status === 422) return { kind: 'duplicate' };
  if (status === 409) return { kind: 'inUse', packages: (j.packages ?? []) as { id: string; name: string }[] };
  if (status === 400) return { kind: 'invalid', errors: (j.errors ?? {}) as Record<string, string> };
  if (status === 404) return { kind: 'notfound' };
  if (status === 403) return { kind: 'forbidden' };
  if (status === 401) return { kind: 'unauthenticated' };
  throw new Error(`Unexpected status ${status}`);
}

export const defaultApi: TiersApi = {
  load: async () => {
    const [t, r, e] = await Promise.all([
      call('GET', '/api/v1/admin/tiers'),
      call('GET', '/api/v1/admin/room-types'),
      call('GET', '/api/v1/admin/exterior-areas'),
    ]);
    for (const x of [t, r, e]) {
      if (x.status === 403) return { kind: 'forbidden' };
      if (x.status === 401) return { kind: 'unauthenticated' };
    }
    const tiers = (t.json as { tiers?: TierDto[] } | null)?.tiers;
    const roomTypes = (r.json as { roomTypes?: RoomTypeDto[] } | null)?.roomTypes;
    const exteriorAreas = (e.json as { exteriorAreas?: RoomTypeDto[] } | null)?.exteriorAreas;
    if (t.status !== 200 || r.status !== 200 || e.status !== 200 || !tiers || !roomTypes || !exteriorAreas) throw new Error('Unexpected status');
    return { kind: 'ok', tiers, roomTypes, exteriorAreas };
  },
  updateTier: (id, input) => toSaved('PUT', `/api/v1/admin/tiers/${encodeURIComponent(id)}`, input),
  createArea: (kind, name) => toSaved('POST', `/api/v1/admin/${kind}`, { name }),
  updateArea: (kind, id, input) => toSaved('PUT', `/api/v1/admin/${kind}/${encodeURIComponent(id)}`, input),
};

type State = { kind: 'loading' } | { kind: 'error' } | LoadResult;

const NOUN: Record<AreaKind, string> = { 'room-types': 'room type', 'exterior-areas': 'area' };

/** SCR-055 Tiers, room types and exterior areas (states: default, error; plus loading and the forbidden/unauthenticated guards). */
export function TiersAdmin({ api = defaultApi }: { api?: TiersApi }) {
  const uid = useId();
  const [state, setState] = useState<State>({ kind: 'loading' });
  const [failure, setFailure] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [editingTier, setEditingTier] = useState<string | null>(null);
  const [tierForm, setTierForm] = useState<TierInput>({ name: '', description: '', qualityRules: '' });
  const [tierErrors, setTierErrors] = useState<Record<string, string>>({});
  const [adding, setAdding] = useState<AreaKind | null>(null);
  const [newName, setNewName] = useState('');
  const [addError, setAddError] = useState<string | null>(null);

  useEffect(() => {
    let cancelled = false;
    api
      .load()
      .then((r) => !cancelled && setState(r))
      .catch(() => !cancelled && setState({ kind: 'error' }));
    return () => {
      cancelled = true;
    };
  }, [api]);

  if (state.kind === 'loading') {
    return (
      <section data-state="loading" aria-label="Tiers admin: loading state">
        <div role="status" aria-live="polite" aria-busy="true">
          <p className="muted">Loading tiers, room types and exterior areas...</p>
          <div className="skeleton" style={{ height: 120 }} />
        </div>
      </section>
    );
  }

  if (state.kind === 'forbidden') {
    return (
      <section data-state="forbidden" aria-label="Tiers admin: forbidden state">
        <div className="empty">
          <h1>Not permitted (403)</h1>
          <p className="muted">Only a Central Admin can manage tiers, room types and exterior areas.</p>
        </div>
      </section>
    );
  }

  if (state.kind === 'unauthenticated' || state.kind === 'error') {
    return (
      <section data-state="error" aria-label="Tiers admin: error state">
        <div className="alert error" role="alert">
          {state.kind === 'unauthenticated' ? (
            <div>Sign in to manage tiers. <Link to="/staff/signin">Staff sign-in</Link></div>
          ) : (
            <div><strong>Something went wrong.</strong> Could not load tiers, room types and exterior areas.</div>
          )}
        </div>
      </section>
    );
  }

  const data: TiersData = state;
  const setData = (next: Partial<TiersData>) => setState({ ...state, ...next });

  /** Common handling of non-ok outcomes; returns true when handled. */
  const guard = (r: Saved<unknown>, what: string): boolean => {
    if (r.kind === 'ok') return false;
    if (r.kind === 'forbidden' || r.kind === 'unauthenticated') setState({ kind: r.kind });
    else if (r.kind === 'inUse') setFailure(`A ${what} in use by a published package cannot be removed.`);
    else if (r.kind === 'notfound') setFailure(`This ${what} no longer exists.`);
    return true;
  };

  const startEdit = (t: TierDto) => {
    setEditingTier(t.id);
    setTierForm({ name: t.name, description: t.description ?? '', qualityRules: t.qualityRules ?? '' });
    setTierErrors({});
    setFailure(null);
    setNotice(null);
  };

  const saveTier = async (e: FormEvent) => {
    e.preventDefault();
    setFailure(null);
    setNotice(null);
    setTierErrors({});
    try {
      const r = await api.updateTier(editingTier!, { name: tierForm.name.trim(), description: tierForm.description.trim(), qualityRules: tierForm.qualityRules.trim() });
      if (r.kind === 'ok') {
        setData({ tiers: data.tiers.map((t) => (t.id === r.value.id ? r.value : t)) });
        setEditingTier(null);
        setNotice(`Saved ${r.value.name} (version ${r.value.version}). New package quotes use these tier settings.`);
      } else if (r.kind === 'invalid') setTierErrors(r.errors);
      else if (r.kind === 'duplicate') setTierErrors({ name: 'Another tier already uses this name.' });
      else guard(r, 'tier');
    } catch {
      setFailure('We could not save the tier. Please try again.');
    }
  };

  const addArea = async (e: FormEvent, kind: AreaKind) => {
    e.preventDefault();
    setFailure(null);
    setNotice(null);
    setAddError(null);
    try {
      const r = await api.createArea(kind, newName.trim());
      if (r.kind === 'ok') {
        const key = kind === 'room-types' ? 'roomTypes' : 'exteriorAreas';
        setData({ [key]: [...data[key], r.value].sort((a, b) => a.name.localeCompare(b.name)) });
        setAdding(null);
        setNewName('');
        setNotice(`Added ${r.value.name}. It is now selectable in packages and the plan builder.`);
      } else if (r.kind === 'invalid') setAddError(r.errors.name ?? 'Check the name.');
      else if (r.kind === 'duplicate') setAddError(`A ${NOUN[kind]} with this name already exists.`);
      else guard(r, NOUN[kind]);
    } catch {
      setFailure(`We could not add the ${NOUN[kind]}. Please try again.`);
    }
  };

  const toggle = async (kind: AreaKind, item: RoomTypeDto) => {
    setFailure(null);
    setNotice(null);
    try {
      const r = await api.updateArea(kind, item.id, { name: item.name, active: !item.active });
      if (r.kind === 'ok') {
        const key = kind === 'room-types' ? 'roomTypes' : 'exteriorAreas';
        setData({ [key]: data[key].map((x) => (x.id === item.id ? r.value : x)) });
        setNotice(`${r.value.name} is now ${r.value.active ? 'active' : 'inactive'}.`);
      } else guard(r, NOUN[kind]);
    } catch {
      setFailure(`We could not update the ${NOUN[kind]}. Please try again.`);
    }
  };

  const areaCard = (kind: AreaKind, title: string, items: RoomTypeDto[], addLabel: string) => (
    <section className="card">
      <h2>{title}</h2>
      {items.length === 0 ? (
        <p className="muted small">None yet.</p>
      ) : (
        <ul>
          {items.map((i) => (
            <li key={i.id}>
              {i.name} {!i.active && <span className="tag">inactive</span>}{' '}
              <button className="btn small secondary" type="button" onClick={() => toggle(kind, i)}>
                {i.active ? 'Deactivate' : 'Activate'}<span className="visually-hidden"> {i.name}</span>
              </button>
            </li>
          ))}
        </ul>
      )}
      {adding === kind ? (
        <form onSubmit={(e) => addArea(e, kind)} noValidate>
          <label htmlFor={`${uid}-${kind}`}>Name</label>
          <input id={`${uid}-${kind}`} value={newName} onChange={(e) => setNewName(e.target.value)} aria-invalid={addError ? true : undefined} aria-describedby={addError ? `${uid}-${kind}-e` : undefined} />
          {addError && <span className="error-text" id={`${uid}-${kind}-e`} role="alert">{addError}</span>}
          <button className="btn small" type="submit">Save</button>{' '}
          <button className="btn small secondary" type="button" onClick={() => { setAdding(null); setAddError(null); }}>Cancel</button>
        </form>
      ) : (
        <button className="btn small secondary" type="button" onClick={() => { setAdding(kind); setNewName(''); setAddError(null); }}>{addLabel}</button>
      )}
    </section>
  );

  return (
    <section data-state={failure ? 'error' : 'default'} aria-label={`Tiers admin: ${failure ? 'error' : 'default'} state`}>
      <h1>Tiers, room types and exterior areas</h1>
      {failure && (
        <div className="alert error" role="alert"><div><strong>Something went wrong.</strong> {failure}</div></div>
      )}
      {notice && <div className="alert success" role="status"><div>{notice}</div></div>}
      <div className="grid cols-3">
        <section className="card">
          <h2>Tiers</h2>
          <ul>
            {data.tiers.map((t) => (
              <li key={t.id}>
                {t.name}{t.description ? `: ${t.description}` : ''}{' '}
                <button className="btn small secondary" type="button" onClick={() => startEdit(t)}>Edit<span className="visually-hidden"> {t.name}</span></button>
              </li>
            ))}
          </ul>
          {editingTier && (
            <form onSubmit={saveTier} noValidate aria-label="Edit tier">
              <label htmlFor={`${uid}-tn`}>Tier name</label>
              <input id={`${uid}-tn`} value={tierForm.name} onChange={(e) => setTierForm({ ...tierForm, name: e.target.value })} aria-invalid={tierErrors.name ? true : undefined} aria-describedby={tierErrors.name ? `${uid}-tn-e` : undefined} />
              {tierErrors.name && <span className="error-text" id={`${uid}-tn-e`} role="alert">{tierErrors.name}</span>}
              <label htmlFor={`${uid}-td`}>Description</label>
              <textarea id={`${uid}-td`} rows={2} value={tierForm.description} onChange={(e) => setTierForm({ ...tierForm, description: e.target.value })} aria-invalid={tierErrors.description ? true : undefined} aria-describedby={tierErrors.description ? `${uid}-td-e` : undefined} />
              {tierErrors.description && <span className="error-text" id={`${uid}-td-e`} role="alert">{tierErrors.description}</span>}
              <label htmlFor={`${uid}-tq`}>Quality rules</label>
              <textarea id={`${uid}-tq`} rows={3} value={tierForm.qualityRules} onChange={(e) => setTierForm({ ...tierForm, qualityRules: e.target.value })} aria-invalid={tierErrors.qualityRules ? true : undefined} aria-describedby={tierErrors.qualityRules ? `${uid}-tq-e` : undefined} />
              {tierErrors.qualityRules && <span className="error-text" id={`${uid}-tq-e`} role="alert">{tierErrors.qualityRules}</span>}
              <button className="btn small" type="submit">Save tier</button>{' '}
              <button className="btn small secondary" type="button" onClick={() => setEditingTier(null)}>Cancel</button>
            </form>
          )}
          <p className="small">Loyalty earn rate: 1x / 1.5x / 2x (set in loyalty rules).</p>
        </section>
        {areaCard('room-types', 'Room types', data.roomTypes, 'Add room type')}
        {areaCard('exterior-areas', 'Exterior areas', data.exteriorAreas, 'Add area')}
      </div>
      <p className="small" style={{ marginTop: '1rem' }}>Next: <Link to="/admin/addons">Add-ons</Link></p>
    </section>
  );
}
