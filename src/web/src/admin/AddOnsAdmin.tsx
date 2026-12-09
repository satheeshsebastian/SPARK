import { useEffect, useId, useState, type FormEvent } from 'react';
import { Link } from 'react-router-dom';
import { call, toSaved, type Saved } from './TiersAdmin';

export interface AddOnDto {
  id: string;
  catalogItemId: string;
  /** Minor currency units (cents). */
  price: number;
  maxQuantity: number;
  packageIds: string[];
  active: boolean;
  version: number;
}

export interface ItemRef {
  id: string;
  name: string;
  active: boolean;
}

export interface AddOnInput {
  catalogItemId: string;
  price: number;
  maxQuantity: number;
  packageIds: string[];
  active?: boolean;
}

export type AddOnsLoad = { kind: 'ok'; addOns: AddOnDto[]; items: ItemRef[] } | { kind: 'forbidden' } | { kind: 'unauthenticated' };

export interface AddOnsApi {
  load: () => Promise<AddOnsLoad>;
  create: (input: AddOnInput) => Promise<Saved<AddOnDto>>;
  update: (id: string, input: AddOnInput) => Promise<Saved<AddOnDto>>;
}

export const defaultApi: AddOnsApi = {
  load: async () => {
    const [a, i] = await Promise.all([call('GET', '/api/v1/admin/addons'), call('GET', '/api/v1/admin/items')]);
    for (const x of [a, i]) {
      if (x.status === 403) return { kind: 'forbidden' };
      if (x.status === 401) return { kind: 'unauthenticated' };
    }
    const addOns = (a.json as { addOns?: AddOnDto[] } | null)?.addOns;
    const items = (i.json as { items?: ItemRef[] } | null)?.items;
    if (a.status !== 200 || i.status !== 200 || !addOns || !items) throw new Error('Unexpected status');
    return { kind: 'ok', addOns, items: items.map((x) => ({ id: x.id, name: x.name, active: x.active })) };
  },
  create: (input) => toSaved('POST', '/api/v1/admin/addons', input),
  update: (id, input) => toSaved('PUT', `/api/v1/admin/addons/${encodeURIComponent(id)}`, input),
};

/** Formats minor units as a dollar amount. */
export const money = (minor: number) => `$${(minor / 100).toFixed(2)}`;

/** Parses a dollar amount ("45", "45.5", "$45.00") to minor units; null when not a positive amount. */
export function parseMoney(text: string): number | null {
  const m = /^\$?\s*(\d{1,6})(?:\.(\d{1,2}))?$/.exec(text.trim());
  if (!m) return null;
  const minor = Number(m[1]) * 100 + Number((m[2] ?? '').padEnd(2, '0') || 0);
  return minor > 0 ? minor : null;
}

const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

type State = { kind: 'loading' } | { kind: 'error' } | AddOnsLoad;

interface Form {
  id: string | null;
  catalogItemId: string;
  price: string;
  maxQuantity: string;
  packages: string;
  active: boolean;
}

/** SCR-056 Add-ons (states: default, empty; plus loading, error and the forbidden/unauthenticated guards). */
export function AddOnsAdmin({ api = defaultApi }: { api?: AddOnsApi }) {
  const uid = useId();
  const [state, setState] = useState<State>({ kind: 'loading' });
  const [form, setForm] = useState<Form | null>(null);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [failure, setFailure] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);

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
      <section data-state="loading" aria-label="Add-ons admin: loading state">
        <div role="status" aria-live="polite" aria-busy="true">
          <p className="muted">Loading add-ons...</p>
          <div className="skeleton" style={{ height: 120 }} />
        </div>
      </section>
    );
  }
  if (state.kind === 'forbidden') {
    return (
      <section data-state="forbidden" aria-label="Add-ons admin: forbidden state">
        <div className="empty">
          <h1>Not permitted (403)</h1>
          <p className="muted">Only a Central Admin can manage add-ons.</p>
        </div>
      </section>
    );
  }
  if (state.kind === 'unauthenticated' || state.kind === 'error') {
    return (
      <section data-state="error" aria-label="Add-ons admin: error state">
        <div className="alert error" role="alert">
          {state.kind === 'unauthenticated' ? (
            <div>Sign in to manage add-ons. <Link to="/staff/signin">Staff sign-in</Link></div>
          ) : (
            <div><strong>Something went wrong.</strong> Could not load add-ons.</div>
          )}
        </div>
      </section>
    );
  }

  const { addOns, items } = state;
  const itemName = (id: string) => items.find((i) => i.id === id)?.name ?? 'Unknown item';
  const usedItemIds = new Set(addOns.map((a) => a.catalogItemId));
  const available = items.filter((i) => i.active && !usedItemIds.has(i.id));

  const openNew = () => {
    setForm({ id: null, catalogItemId: available[0]?.id ?? '', price: '', maxQuantity: '4', packages: '', active: true });
    setErrors({});
    setFailure(null);
    setNotice(null);
  };
  const openEdit = (a: AddOnDto) => {
    setForm({ id: a.id, catalogItemId: a.catalogItemId, price: (a.price / 100).toFixed(2), maxQuantity: String(a.maxQuantity), packages: a.packageIds.join('\n'), active: a.active });
    setErrors({});
    setFailure(null);
    setNotice(null);
  };

  const onSubmit = async (e: FormEvent) => {
    e.preventDefault();
    if (!form) return;
    const next: Record<string, string> = {};
    const price = parseMoney(form.price);
    if (price === null) next.price = 'Enter a price greater than zero, for example 45.00.';
    const qty = Number(form.maxQuantity);
    if (!Number.isInteger(qty) || qty < 1 || qty > 99) next.maxQuantity = 'Maximum quantity must be between 1 and 99.';
    if (!form.catalogItemId) next.catalogItemId = 'Choose a catalog item.';
    const packageIds = form.packages.split(/[\s,;]+/).filter(Boolean);
    if (packageIds.some((p) => !GUID.test(p))) next.packageIds = 'Package ids must be valid ids, one per line.';
    setErrors(next);
    setFailure(null);
    setNotice(null);
    if (Object.keys(next).length > 0) return;

    const input: AddOnInput = { catalogItemId: form.catalogItemId, price: price!, maxQuantity: qty, packageIds, ...(form.id ? { active: form.active } : {}) };
    setSaving(true);
    try {
      const r = form.id ? await api.update(form.id, input) : await api.create(input);
      if (r.kind === 'ok') {
        setState({ ...state, addOns: form.id ? addOns.map((a) => (a.id === r.value.id ? r.value : a)) : [...addOns, r.value] });
        setForm(null);
        setNotice(`Saved add-on ${itemName(r.value.catalogItemId)} (version ${r.value.version}). New quotes use it only for its allowed packages.`);
      } else if (r.kind === 'invalid') setErrors(r.errors);
      else if (r.kind === 'duplicate') setErrors({ catalogItemId: 'An add-on for this catalog item already exists.' });
      else if (r.kind === 'forbidden' || r.kind === 'unauthenticated') setState({ kind: r.kind });
      else setFailure('This add-on no longer exists.');
    } catch {
      setFailure('We could not save the add-on. Please try again.');
    } finally {
      setSaving(false);
    }
  };

  const err = (key: string, el: string) => errors[key] && <span className="error-text" id={`${uid}-${el}-e`} role="alert">{errors[key]}</span>;
  const aria = (key: string, el: string) => (errors[key] ? { 'aria-invalid': true as const, 'aria-describedby': `${uid}-${el}-e` } : {});

  const formEl = form && (
    <form onSubmit={onSubmit} className="card" noValidate aria-label={form.id ? 'Edit add-on' : 'New add-on'}>
      <h2>{form.id ? 'Edit add-on' : 'New add-on'}</h2>
      <label htmlFor={`${uid}-i`}>Catalog item</label>
      <select id={`${uid}-i`} value={form.catalogItemId} disabled={form.id !== null} onChange={(e) => setForm({ ...form, catalogItemId: e.target.value })} {...aria('catalogItemId', 'i')}>
        {form.id === null && available.length === 0 && <option value="">No catalog items available</option>}
        {(form.id ? items.filter((i) => i.id === form.catalogItemId) : available).map((i) => <option key={i.id} value={i.id}>{i.name}</option>)}
      </select>
      {err('catalogItemId', 'i')}
      <label htmlFor={`${uid}-p`}>Price (USD)</label>
      <input id={`${uid}-p`} inputMode="decimal" value={form.price} onChange={(e) => setForm({ ...form, price: e.target.value })} {...aria('price', 'p')} />
      {err('price', 'p')}
      <label htmlFor={`${uid}-q`}>Maximum quantity</label>
      <input id={`${uid}-q`} inputMode="numeric" value={form.maxQuantity} onChange={(e) => setForm({ ...form, maxQuantity: e.target.value })} {...aria('maxQuantity', 'q')} />
      {err('maxQuantity', 'q')}
      <label htmlFor={`${uid}-k`}>Allowed package ids (one per line)</label>
      <textarea id={`${uid}-k`} rows={3} value={form.packages} onChange={(e) => setForm({ ...form, packages: e.target.value })} {...aria('packageIds', 'k')} />
      {err('packageIds', 'k')}
      {form.id && (
        <div className="field">
          <label htmlFor={`${uid}-a`}>
            <input id={`${uid}-a`} type="checkbox" checked={form.active} onChange={(e) => setForm({ ...form, active: e.target.checked })} /> Active (clear to stop offering)
          </label>
        </div>
      )}
      <button className="btn" type="submit" disabled={saving}>{saving ? 'Saving...' : 'Save add-on'}</button>{' '}
      <button className="btn secondary" type="button" onClick={() => setForm(null)}>Cancel</button>
    </form>
  );

  const banners = (
    <>
      {failure && <div className="alert error" role="alert"><div><strong>Something went wrong.</strong> {failure}</div></div>}
      {notice && <div className="alert success" role="status"><div>{notice}</div></div>}
    </>
  );

  if (addOns.length === 0 && !form) {
    return (
      <section data-state="empty" aria-label="Add-ons admin: empty state">
        {banners}
        <div className="empty card">
          <h2>No add-ons yet</h2>
          <p className="muted">Add-ons are optional extra catalog items.</p>
          <button className="btn" type="button" onClick={openNew}>New add-on</button>
        </div>
      </section>
    );
  }

  return (
    <section data-state="default" aria-label="Add-ons admin: default state">
      <h1>Add-ons</h1>
      {banners}
      {addOns.length > 0 && (
        <div className="table-wrap" role="region" aria-label="Add-ons" tabIndex={0}>
          <table>
            <caption className="visually-hidden">Add-ons</caption>
            <thead>
              <tr>
                <th scope="col">Add-on (catalog item)</th>
                <th scope="col">Price</th>
                <th scope="col">Max qty</th>
                <th scope="col">Allowed packages</th>
                <th scope="col">Status</th>
                <th scope="col">Actions</th>
              </tr>
            </thead>
            <tbody>
              {addOns.map((a) => (
                <tr key={a.id}>
                  <th scope="row">{itemName(a.catalogItemId)}</th>
                  <td>{money(a.price)}</td>
                  <td>{a.maxQuantity}</td>
                  <td>{a.packageIds.length === 0 ? 'None' : `${a.packageIds.length} ${a.packageIds.length === 1 ? 'package' : 'packages'}`}</td>
                  <td><span className="tag">{a.active ? 'active' : 'inactive'}</span></td>
                  <td><button className="btn small secondary" type="button" onClick={() => openEdit(a)}>Edit<span className="visually-hidden"> {itemName(a.catalogItemId)}</span></button></td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {formEl ?? <button className="btn" type="button" onClick={openNew}>New add-on</button>}
      <p className="small" style={{ marginTop: '1rem' }}>Next: <Link to="/admin/seasons">Seasons and booking windows</Link></p>
    </section>
  );
}
