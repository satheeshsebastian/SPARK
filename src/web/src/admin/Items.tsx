import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { STAFF_SESSION_KEY } from './StaffSignIn';

export interface ItemDto {
  id: string;
  sku: string;
  name: string;
  category: string;
  unit: string;
  description: string | null;
  imageUrl: string | null;
  imageAlt: string | null;
  active: boolean;
  version: number;
}

export interface ItemInput {
  sku: string;
  name: string;
  category: string;
  unit: string;
  description: string;
  imageUrl: string;
  imageAlt: string;
  active?: boolean;
}

export type LoadResult =
  | { kind: 'ok'; items: ItemDto[] }
  | { kind: 'forbidden' }
  | { kind: 'unauthenticated' };

export type OneResult =
  | { kind: 'ok'; item: ItemDto }
  | { kind: 'notfound' }
  | { kind: 'forbidden' }
  | { kind: 'unauthenticated' };

export type SaveResult =
  | { kind: 'ok'; item: ItemDto }
  | { kind: 'skuExists' }
  | { kind: 'inUse'; packages: { id: string; name: string }[] }
  | { kind: 'invalid'; errors: Record<string, string> }
  | { kind: 'notfound' }
  | { kind: 'forbidden' }
  | { kind: 'unauthenticated' };

export interface ItemsApi {
  load: () => Promise<LoadResult>;
  get: (id: string) => Promise<OneResult>;
  create: (input: ItemInput) => Promise<SaveResult>;
  update: (id: string, input: ItemInput) => Promise<SaveResult>;
}

export const CATEGORIES = ['Door', 'Greenery', 'Lighting', 'Tabletop', 'Seasonal'];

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

async function save(method: string, path: string, input: ItemInput): Promise<SaveResult> {
  const { status, json } = await call(method, path, input);
  const j = (json ?? {}) as Record<string, unknown>;
  if (status === 200 || status === 201) return { kind: 'ok', item: json as ItemDto };
  if (status === 422 && j.code === 'SKU_EXISTS') return { kind: 'skuExists' };
  if (status === 409 && j.code === 'ITEM_IN_USE') return { kind: 'inUse', packages: (j.packages ?? []) as { id: string; name: string }[] };
  if (status === 400) return { kind: 'invalid', errors: (j.errors ?? {}) as Record<string, string> };
  if (status === 404) return { kind: 'notfound' };
  if (status === 403) return { kind: 'forbidden' };
  if (status === 401) return { kind: 'unauthenticated' };
  throw new Error(`Unexpected status ${status}`);
}

export const defaultApi: ItemsApi = {
  load: async () => {
    const { status, json } = await call('GET', '/api/v1/admin/items');
    if (status === 403) return { kind: 'forbidden' };
    if (status === 401) return { kind: 'unauthenticated' };
    const items = (json as { items?: ItemDto[] } | null)?.items;
    if (status !== 200 || !Array.isArray(items)) throw new Error(`Unexpected status ${status}`);
    return { kind: 'ok', items };
  },
  get: async (id) => {
    const { status, json } = await call('GET', `/api/v1/admin/items/${encodeURIComponent(id)}`);
    if (status === 200) return { kind: 'ok', item: json as ItemDto };
    if (status === 404) return { kind: 'notfound' };
    if (status === 403) return { kind: 'forbidden' };
    if (status === 401) return { kind: 'unauthenticated' };
    throw new Error(`Unexpected status ${status}`);
  },
  create: (input) => save('POST', '/api/v1/admin/items', input),
  update: (id, input) => save('PUT', `/api/v1/admin/items/${encodeURIComponent(id)}`, input),
};

type State = { kind: 'loading' } | { kind: 'error' } | LoadResult;

/** SCR-051 Catalog items (states: default, empty, error; plus loading and the forbidden/unauthenticated guards). */
export function Items({ api = defaultApi }: { api?: ItemsApi }) {
  const [state, setState] = useState<State>({ kind: 'loading' });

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
      <section data-state="loading" aria-label="Catalog items: loading state">
        <div role="status" aria-live="polite" aria-busy="true">
          <p className="muted">Loading items...</p>
          <div className="skeleton" style={{ height: 28, width: '60%' }} />
          <div className="skeleton" style={{ height: 120 }} />
        </div>
      </section>
    );
  }

  if (state.kind === 'forbidden') {
    return (
      <section data-state="forbidden" aria-label="Catalog items: forbidden state">
        <div className="empty">
          <h1>Not permitted (403)</h1>
          <p className="muted">Only a Central Admin can manage catalog items.</p>
        </div>
      </section>
    );
  }

  if (state.kind === 'unauthenticated' || state.kind === 'error') {
    return (
      <section data-state="error" aria-label="Catalog items: error state">
        <div className="alert error" role="alert">
          {state.kind === 'unauthenticated' ? (
            <div>Sign in to manage catalog items. <Link to="/staff/signin">Staff sign-in</Link></div>
          ) : (
            <div><strong>Something went wrong.</strong> Could not load items.</div>
          )}
        </div>
      </section>
    );
  }

  if (state.items.length === 0) {
    return (
      <section data-state="empty" aria-label="Catalog items: empty state">
        <div className="empty card">
          <h2>No catalog items yet</h2>
          <p className="muted">Create items first; packages are built from them.</p>
          <Link className="btn" to="/admin/items/new">New item</Link>
        </div>
      </section>
    );
  }

  return (
    <section data-state="default" aria-label="Catalog items: default state">
      <h1>Catalog items</h1>
      <div className="row">
        <Link className="btn" to="/admin/items/new">New item</Link>
      </div>
      <div className="table-wrap" role="region" aria-label="Catalog items" tabIndex={0}>
        <table>
          <caption className="visually-hidden">Catalog items</caption>
          <thead>
            <tr>
              <th scope="col">Item</th>
              <th scope="col">SKU</th>
              <th scope="col">Category</th>
              <th scope="col">Unit</th>
              <th scope="col">Status</th>
              <th scope="col">Actions</th>
            </tr>
          </thead>
          <tbody>
            {state.items.map((i) => (
              <tr key={i.id}>
                <th scope="row">{i.name}</th>
                <td>{i.sku}</td>
                <td>{i.category}</td>
                <td>{i.unit}</td>
                <td><span className="tag">{i.active ? 'active' : 'retired'}</span></td>
                <td><Link to={`/admin/items/${i.id}`}>Edit<span className="visually-hidden"> {i.name}</span></Link></td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <p className="small muted">Retiring an item that a published package uses is blocked until the package is updated.</p>
    </section>
  );
}
