import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { STAFF_SESSION_KEY } from './StaffSignIn';

export type PackageStatus = 'DRAFT' | 'PUBLISHED' | 'RETIRED';

export interface PackageSummary {
  id: string;
  name: string;
  collection: string;
  seasonWindowId: string | null;
  defaultRooms: number;
  maxRooms: number;
  status: PackageStatus;
  version: number;
}

export interface TierContent {
  tierId: string;
  quantity: number;
  qualityNote: string | null;
}

export interface PackageScopeItem {
  catalogItemId: string;
  perTier: TierContent[];
}

export interface PackageScopeDto {
  roomTypeId: string | null;
  areaId: string | null;
  optional: boolean;
  optionalPrice: number | null;
  items: PackageScopeItem[];
}

export interface PackagePartDto {
  kind: 'INTERIOR' | 'EXTERIOR';
  scopes: PackageScopeDto[];
}

export interface PackagePriceDto {
  part: 'INTERIOR' | 'EXTERIOR';
  tierId: string;
  basePrice: number;
  extraRoomPrice: number | null;
  effectiveFrom: string;
  version: number;
}

export interface PackageDetail extends PackageSummary {
  description: string | null;
  imageUrl: string | null;
  imageAlt: string | null;
  parts: PackagePartDto[];
  prices: PackagePriceDto[];
}

export interface SeasonDto {
  id: string;
  collection: string;
  year: number;
  bookingOpens: string;
  bookingCloses: string;
  serviceStart: string;
  serviceEnd: string;
}

export interface TierDto {
  id: string;
  code: string;
  name: string;
}

export interface NamedDto {
  id: string;
  name: string;
  active?: boolean;
}

export interface PackageInput {
  name: string;
  collection: string;
  defaultRooms: number | null;
  maxRooms: number | null;
  seasonWindowId: string | null;
  description: string;
  imageUrl: string;
  imageAlt: string;
}

export interface ScopeInput {
  roomTypeId?: string;
  areaId?: string;
  optional: boolean;
  optionalPrice: number | null;
  items: { catalogItemId: string; perTier: { tierId: string; quantity: number; qualityNote: string }[] }[];
}

export interface PriceInput {
  part: 'INTERIOR' | 'EXTERIOR';
  tierId: string;
  basePrice: number;
  extraRoomPrice?: number;
  effectiveFrom?: string;
}

export type ApiResult<T> =
  | { kind: 'ok'; value: T }
  | { kind: 'invalid'; errors: Record<string, string> }
  | { kind: 'incomplete'; missing: string[] }
  | { kind: 'conflict' }
  | { kind: 'notfound' }
  | { kind: 'forbidden' }
  | { kind: 'unauthenticated' };

export interface PackagesApi {
  list: () => Promise<ApiResult<PackageSummary[]>>;
  seasons: () => Promise<ApiResult<SeasonDto[]>>;
  retire: (id: string) => Promise<ApiResult<PackageDetail>>;
  get: (id: string) => Promise<ApiResult<PackageDetail>>;
  create: (input: PackageInput) => Promise<ApiResult<PackageDetail>>;
  update: (id: string, input: PackageInput) => Promise<ApiResult<PackageDetail>>;
  savePart: (id: string, kind: 'INTERIOR' | 'EXTERIOR', scopes: ScopeInput[]) => Promise<ApiResult<PackageDetail>>;
  savePrices: (id: string, prices: PriceInput[]) => Promise<ApiResult<PackageDetail>>;
  publish: (id: string) => Promise<ApiResult<PackageDetail>>;
  tiers: () => Promise<ApiResult<TierDto[]>>;
  items: () => Promise<ApiResult<NamedDto[]>>;
  roomTypes: () => Promise<ApiResult<NamedDto[]>>;
  areas: () => Promise<ApiResult<NamedDto[]>>;
  addOns: () => Promise<ApiResult<{ catalogItemId: string; packageIds: string[]; active: boolean }[]>>;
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

async function request<T>(method: string, path: string, body?: unknown, pick?: (json: unknown) => T): Promise<ApiResult<T>> {
  const token = staffToken();
  if (!token) return { kind: 'unauthenticated' };
  const res = await fetch(path, {
    method,
    headers: { Authorization: `Bearer ${token}`, Accept: 'application/json', ...(body !== undefined ? { 'Content-Type': 'application/json' } : {}) },
    body: body !== undefined ? JSON.stringify(body) : undefined,
  });
  const json: unknown = await res.json().catch(() => null);
  const j = (json ?? {}) as Record<string, unknown>;
  if (res.status === 200 || res.status === 201) return { kind: 'ok', value: pick ? pick(json) : (json as T) };
  if (res.status === 400) return { kind: 'invalid', errors: (j.errors ?? {}) as Record<string, string> };
  if (res.status === 422 && j.code === 'PACKAGE_INCOMPLETE') return { kind: 'incomplete', missing: (j.missing ?? []) as string[] };
  if (res.status === 409) return { kind: 'conflict' };
  if (res.status === 404) return { kind: 'notfound' };
  if (res.status === 403) return { kind: 'forbidden' };
  if (res.status === 401) return { kind: 'unauthenticated' };
  throw new Error(`Unexpected status ${res.status}`);
}

const field = <T,>(key: string) => (json: unknown): T => {
  const v = (json as Record<string, unknown> | null)?.[key];
  if (!Array.isArray(v)) throw new Error('Unexpected response');
  return v as T;
};

const base = '/api/v1/admin/packages';

export const defaultApi: PackagesApi = {
  list: () => request('GET', base, undefined, field<PackageSummary[]>('packages')),
  seasons: () => request('GET', '/api/v1/admin/seasons', undefined, field<SeasonDto[]>('seasons')),
  retire: (id) => request('POST', `${base}/${encodeURIComponent(id)}/retire`),
  get: (id) => request('GET', `${base}/${encodeURIComponent(id)}`),
  create: (input) => request('POST', base, input),
  update: (id, input) => request('PUT', `${base}/${encodeURIComponent(id)}`, input),
  savePart: (id, kind, scopes) => request('PUT', `${base}/${encodeURIComponent(id)}/parts/${kind}`, { scopes }),
  savePrices: (id, prices) => request('PUT', `${base}/${encodeURIComponent(id)}/prices`, prices),
  publish: (id) => request('POST', `${base}/${encodeURIComponent(id)}/publish`),
  tiers: () => request('GET', '/api/v1/admin/tiers', undefined, field<TierDto[]>('tiers')),
  items: () => request('GET', '/api/v1/admin/items', undefined, field<NamedDto[]>('items')),
  roomTypes: () => request('GET', '/api/v1/admin/room-types', undefined, field<NamedDto[]>('roomTypes')),
  areas: () => request('GET', '/api/v1/admin/exterior-areas', undefined, field<NamedDto[]>('exteriorAreas')),
    addOns: () => request('GET', '/api/v1/admin/addons', undefined, field<{ catalogItemId: string; packageIds: string[]; active: boolean }[]>('addOns')),
};

const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];

/** "2026-08-15" to "Aug 15" without time-zone shifts. */
export function shortDate(iso: string): string {
  const [, m, d] = iso.split('-');
  return `${MONTHS[Number(m) - 1] ?? m} ${Number(d)}`;
}

export function windowLabel(seasons: SeasonDto[], id: string | null): string {
  const s = seasons.find((x) => x.id === id);
  return s ? `${shortDate(s.bookingOpens)} - ${shortDate(s.bookingCloses)}` : 'Not set';
}

type State =
  | { kind: 'loading' }
  | { kind: 'error' }
  | { kind: 'forbidden' }
  | { kind: 'unauthenticated' }
  | { kind: 'ready'; packages: PackageSummary[]; seasons: SeasonDto[] };

/** SCR-053 Packages (admin) (states: default, empty, error; plus loading and the forbidden/unauthenticated guards). */
export function PackagesAdmin({ api = defaultApi }: { api?: PackagesApi }) {
  const [state, setState] = useState<State>({ kind: 'loading' });
  const [notice, setNotice] = useState<string | null>(null);
  const [problem, setProblem] = useState<string | null>(null);

  useEffect(() => {
    let cancelled = false;
    Promise.all([api.list(), api.seasons()])
      .then(([p, s]) => {
        if (cancelled) return;
        if (p.kind === 'forbidden' || s.kind === 'forbidden') setState({ kind: 'forbidden' });
        else if (p.kind === 'unauthenticated' || s.kind === 'unauthenticated') setState({ kind: 'unauthenticated' });
        else if (p.kind === 'ok' && s.kind === 'ok') setState({ kind: 'ready', packages: p.value, seasons: s.value });
        else setState({ kind: 'error' });
      })
      .catch(() => !cancelled && setState({ kind: 'error' }));
    return () => {
      cancelled = true;
    };
  }, [api]);

  const retire = async (p: PackageSummary) => {
    setNotice(null);
    setProblem(null);
    try {
      const r = await api.retire(p.id);
      if (r.kind === 'ok') {
        setState((s) => (s.kind === 'ready' ? { ...s, packages: s.packages.map((x) => (x.id === p.id ? { ...x, status: 'RETIRED', version: r.value.version } : x)) } : s));
        setNotice(`${p.name} is retired. It no longer appears in the catalog or the assistant; confirmed orders and reports still show it.`);
      } else if (r.kind === 'conflict') setProblem(`${p.name} cannot be retired in its current status.`);
      else if (r.kind === 'notfound') setProblem(`${p.name} no longer exists.`);
      else if (r.kind === 'forbidden') setProblem('You do not have permission to retire packages.');
      else setProblem('Sign in again to retire packages.');
    } catch {
      setProblem(`Could not retire ${p.name}. Please try again.`);
    }
  };

  if (state.kind === 'loading') {
    return (
      <section data-state="loading" aria-label="Packages admin: loading state">
        <div role="status" aria-live="polite" aria-busy="true">
          <p className="muted">Loading packages...</p>
          <div className="skeleton" style={{ height: 28, width: '60%' }} />
          <div className="skeleton" style={{ height: 120 }} />
        </div>
      </section>
    );
  }

  if (state.kind === 'forbidden') {
    return (
      <section data-state="forbidden" aria-label="Packages admin: forbidden state">
        <div className="empty">
          <h1>Not permitted (403)</h1>
          <p className="muted">Only a Central Admin can manage packages.</p>
        </div>
      </section>
    );
  }

  if (state.kind === 'unauthenticated' || state.kind === 'error') {
    return (
      <section data-state="error" aria-label="Packages admin: error state">
        <div className="alert error" role="alert">
          {state.kind === 'unauthenticated' ? (
            <div>Sign in to manage packages. <Link to="/staff/signin">Staff sign-in</Link></div>
          ) : (
            <div><strong>Something went wrong.</strong> Could not load packages. </div>
          )}
        </div>
      </section>
    );
  }

  if (state.packages.length === 0) {
    return (
      <section data-state="empty" aria-label="Packages admin: empty state">
        <div className="empty card">
          <h2>No packages yet</h2>
          <p className="muted">Create a package from catalog items.</p>
          <Link className="btn" to="/admin/packages/new">New package</Link>
        </div>
      </section>
    );
  }

  return (
    <section data-state="default" aria-label="Packages admin: default state">
      <h1>Packages</h1>
      {problem && <div className="alert error" role="alert"><div>{problem}</div></div>}
      {notice && <div className="alert success" role="status"><div>{notice}</div></div>}
      <div className="row">
        <Link className="btn" to="/admin/packages/new">New package</Link>
      </div>
      <div className="table-wrap" role="region" aria-label="Packages" tabIndex={0}>
        <table>
          <caption className="visually-hidden">Packages</caption>
          <thead>
            <tr>
              <th scope="col">Package</th>
              <th scope="col">Collection</th>
              <th scope="col">Season window</th>
              <th scope="col">Default rooms</th>
              <th scope="col">Status</th>
              <th scope="col">Actions</th>
            </tr>
          </thead>
          <tbody>
            {state.packages.map((p) => (
              <tr key={p.id}>
                <th scope="row">{p.name}</th>
                <td>{p.collection}</td>
                <td>{windowLabel(state.seasons, p.seasonWindowId)}</td>
                <td>{p.defaultRooms}</td>
                <td><span className="tag">{p.status.toLowerCase()}</span></td>
                <td>
                  {p.status !== 'RETIRED' && <Link to={`/admin/packages/${p.id}`} aria-label={`Edit ${p.name}`}>Edit</Link>}
                  {p.status === 'PUBLISHED' && (
                    <>
                      {' '}&middot;{' '}
                      <button className="btn small secondary" type="button" aria-label={`Retire ${p.name}`} onClick={() => void retire(p)}>
                        Retire
                      </button>
                    </>
                  )}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </section>
  );
}
