import { useCallback, useEffect, useState, type FormEvent } from 'react';
import { Link, Navigate } from 'react-router-dom';
import { Field } from '../components/Field';
import { AccountTabs, LoadingState, UnauthorizedError, authHeaders, sessionCredential } from './Profile';

export type HomeTypeCode = 'single-family' | 'townhome' | 'condo';

export interface Home {
  id: string;
  nickname: string | null;
  street: string;
  city: string;
  state: string;
  zip: string;
  country: string;
  homeType: HomeTypeCode;
  sizeSqFt: number;
  notes: string | null;
  serviceable: boolean;
  locationId: string | null;
}

export interface HomeInput {
  nickname: string;
  street: string;
  city: string;
  state: string;
  zip: string;
  country: 'US';
  homeType: HomeTypeCode;
  sizeSqFt: number | null;
}

export type HomeSaveResult = { status: 'ok'; home: Home } | { status: 'invalid'; fields: Record<string, string> };

export interface HomesApi {
  list: () => Promise<Home[]>;
  create: (h: HomeInput) => Promise<HomeSaveResult>;
  update: (id: string, h: HomeInput) => Promise<HomeSaveResult>;
  remove: (id: string) => Promise<void>;
}

const BASE = '/api/v1/me/homes';

async function write(method: 'POST' | 'PUT', url: string, h: HomeInput): Promise<HomeSaveResult> {
  const res = await fetch(url, { method, headers: authHeaders({ 'Content-Type': 'application/json' }), body: JSON.stringify(h) });
  if (res.status === 401) throw new UnauthorizedError();
  if (res.status === 422) return { status: 'invalid', fields: ((await res.json()) as { fields?: Record<string, string> }).fields ?? {} };
  if (!res.ok) throw new Error('Could not save home');
  return { status: 'ok', home: (await res.json()) as Home };
}

export const defaultApi: HomesApi = {
  async list() {
    const res = await fetch(BASE, { headers: authHeaders() });
    if (res.status === 401) throw new UnauthorizedError();
    if (!res.ok) throw new Error('Could not load homes');
    return ((await res.json()) as { homes: Home[] }).homes;
  },
  create: (h) => write('POST', BASE, h),
  update: (id, h) => write('PUT', `${BASE}/${encodeURIComponent(id)}`, h),
  async remove(id) {
    const res = await fetch(`${BASE}/${encodeURIComponent(id)}`, { method: 'DELETE', headers: authHeaders() });
    if (res.status === 401) throw new UnauthorizedError();
    if (!res.ok && res.status !== 404) throw new Error('Could not remove home');
  },
};

export const SELECTED_HOME_KEY = 'spark.selectedHome';

/** The one home a flow is configuring (AC-009). Flows read this id and fetch only that home from the API. */
export function getSelectedHomeId(): string | null {
  return sessionStorage.getItem(SELECTED_HOME_KEY);
}
export function selectHome(id: string): void {
  sessionStorage.setItem(SELECTED_HOME_KEY, id);
}

const STATES = ('AL AK AZ AR CA CO CT DE DC FL GA HI ID IL IN IA KS KY LA ME MD MA MI MN MS MO MT NE NV NH NJ NM NY NC ND OH OK OR PA RI SC SD TN TX UT VT VA WA WV WI WY').split(' ');
const TYPES: { value: HomeTypeCode; label: string }[] = [
  { value: 'single-family', label: 'Single-family' },
  { value: 'townhome', label: 'Townhome' },
  { value: 'condo', label: 'Condo' },
];
const typeLabel = (t: HomeTypeCode) => TYPES.find((x) => x.value === t)?.label ?? t;

const emptyForm = (): HomeInput => ({ nickname: '', street: '', city: '', state: 'TX', zip: '', country: 'US', homeType: 'single-family', sizeSqFt: null });

type View = 'loading' | 'ready' | 'loadError';

/** SCR-006 Account: homes (states: default, empty, error, loading). AC-008, AC-009. */
export function Homes({ api = defaultApi }: { api?: HomesApi }) {
  const [view, setView] = useState<View>('loading');
  const [signedOut, setSignedOut] = useState(sessionCredential() === null);
  const [homes, setHomes] = useState<Home[]>([]);
  const [form, setForm] = useState<HomeInput>(emptyForm());
  const [editingId, setEditingId] = useState<string | null>(null);
  const [formOpen, setFormOpen] = useState(false);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [notice, setNotice] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [selected, setSelected] = useState<string | null>(getSelectedHomeId());
  const [saving, setSaving] = useState(false);

  const fail = useCallback((e: unknown, fallback: () => void) => {
    if (e instanceof UnauthorizedError) setSignedOut(true);
    else fallback();
  }, []);

  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    if (signedOut) return;
    let cancelled = false;
    api.list().then(
      (list) => {
        if (cancelled) return;
        setHomes(list);
        setView('ready');
      },
      (e: unknown) => {
        if (cancelled) return;
        fail(e, () => setView('loadError'));
      },
    );
    return () => {
      cancelled = true;
    };
  }, [api, fail, signedOut, attempt]);

  const set = <K extends keyof HomeInput>(k: K, v: HomeInput[K]) => setForm((f) => ({ ...f, [k]: v }));

  function startEdit(h: Home) {
    setEditingId(h.id);
    setForm({ nickname: h.nickname ?? '', street: h.street, city: h.city, state: h.state, zip: h.zip, country: 'US', homeType: h.homeType, sizeSqFt: h.sizeSqFt });
    setErrors({});
    setNotice(null);
    setFormOpen(true);
  }

  function startAdd() {
    setEditingId(null);
    setForm(emptyForm());
    setErrors({});
    setNotice(null);
    setFormOpen(true);
  }

  async function onSubmit(e: FormEvent) {
    e.preventDefault();
    setSaving(true);
    setNotice(null);
    setActionError(null);
    try {
      const r = editingId ? await api.update(editingId, form) : await api.create(form);
      if (r.status === 'invalid') {
        setErrors(r.fields);
        return;
      }
      setErrors({});
      setNotice('Home saved. We will check service availability next.');
      setForm(emptyForm());
      setEditingId(null);
      setFormOpen(false);
      setHomes(await api.list());
    } catch (err) {
      fail(err, () => setActionError('We could not save your home. Please try again.'));
    } finally {
      setSaving(false);
    }
  }

  async function onRemove(h: Home) {
    setNotice(null);
    setActionError(null);
    try {
      await api.remove(h.id);
      if (getSelectedHomeId() === h.id) {
        sessionStorage.removeItem(SELECTED_HOME_KEY);
        setSelected(null);
      }
      setHomes(await api.list());
      setNotice('Home removed.');
    } catch (err) {
      fail(err, () => setActionError('We could not remove that home. Please try again.'));
    }
  }

  function onSelect(h: Home) {
    selectHome(h.id);
    setSelected(h.id);
  }

  if (signedOut) return <Navigate to="/signin" replace />;
  if (view === 'loading') return <LoadingState label="Account: homes: loading state" text="Loading your homes..." />;

  if (view === 'loadError') {
    return (
      <section aria-label="Account: homes: error state">
        <h1>Your homes</h1>
        <div className="alert error" role="alert">
          <div>
            <strong>Something went wrong.</strong> We could not load your homes.
            <p style={{ margin: '.5rem 0 0' }}>
              <button type="button" className="btn small secondary" onClick={() => { setView('loading'); setAttempt((n) => n + 1); }}>Try again</button>
            </p>
          </div>
        </div>
      </section>
    );
  }

  const errorCount = Object.keys(errors).length;
  const showForm = formOpen || homes.length === 0;
  const hasHomes = homes.length > 0;

  const formCard = (
    <div className="card" style={{ marginTop: hasHomes ? '1.5rem' : '1rem', maxWidth: 640 }}>
      <h2>{editingId ? 'Edit home' : 'Add a home'}</h2>
      {errorCount > 0 && (
        <div className="alert error" role="alert">{errorCount === 1 ? 'Please fix the field below.' : 'Please fix the fields below.'}</div>
      )}
      <form onSubmit={onSubmit} noValidate>
        <Field id="h-name" name="h-name" label="Home name (optional)" type="text" value={form.nickname} error={errors.nickname}
          onChange={(e) => set('nickname', e.target.value)} />
        <Field id="h-street" name="h-street" label="Street address *" type="text" value={form.street} required error={errors.street}
          onChange={(e) => set('street', e.target.value)} />
        <div className="grid cols-2">
          <Field id="h-city" name="h-city" label="City *" type="text" value={form.city} required error={errors.city}
            onChange={(e) => set('city', e.target.value)} />
          <Field id="h-state" label="State" error={errors.state ?? errors.country}
            render={(aria) => (
              <select {...aria} name="h-state" value={form.state} onChange={(e) => set('state', e.target.value)}>
                {STATES.map((s) => <option key={s} value={s}>{s}</option>)}
              </select>
            )} />
        </div>
        <Field id="h-zip" name="h-zip" label="ZIP code *" type="text" value={form.zip} required inputMode="numeric" autoComplete="postal-code"
          hint="US addresses only." error={errors.zip} onChange={(e) => set('zip', e.target.value)} />
        <Field id="h-type" label="Home type" error={errors.homeType}
          render={(aria) => (
            <select {...aria} name="h-type" value={form.homeType} onChange={(e) => set('homeType', e.target.value as HomeTypeCode)}>
              {TYPES.map((t) => <option key={t.value} value={t.value}>{t.label}</option>)}
            </select>
          )} />
        <Field id="h-size" name="h-size" label="Size (sq ft) *" type="number" min={200} max={50000} required value={form.sizeSqFt ?? ''}
          error={errors.sizeSqFt} onChange={(e) => set('sizeSqFt', e.target.value === '' ? null : Number(e.target.value))} />
        <button className="btn" type="submit" disabled={saving}>Save home</button>{' '}
        {hasHomes && <button className="btn secondary" type="button" onClick={() => { setFormOpen(false); setEditingId(null); setErrors({}); }}>Cancel</button>}
      </form>
    </div>
  );

  return (
    <section aria-label={hasHomes ? 'Account: homes: default state' : 'Account: homes: empty state'}>
      <h1>Your homes</h1>
      <AccountTabs current="homes" />
      {notice && <div className="alert success" role="status">{notice}</div>}
      {actionError && <div className="alert error" role="alert">{actionError}</div>}
      {hasHomes ? (
        <div className="grid cols-2" style={{ marginTop: '1rem' }}>
          {homes.map((h) => (
            <article className="card" key={h.id} aria-labelledby={`home-${h.id}`}>
              <h2 id={`home-${h.id}`}>{h.nickname ?? h.street}</h2>
              <p>
                {h.street}, {h.city}, {h.state} {h.zip}<br />
                {typeLabel(h.homeType)}, {h.sizeSqFt.toLocaleString('en-US')} sq ft
              </p>
              <p>
                {h.serviceable && <span className="tag success">Serviceable</span>}{' '}
                {selected === h.id && <span className="tag">Selected</span>}
              </p>
              <div className="row">
                <Link className="btn small secondary" to={`/availability?homeId=${encodeURIComponent(h.id)}`} onClick={() => onSelect(h)}
                  aria-label={`Check availability for ${h.nickname ?? h.street}`}>Check availability</Link>
                <button type="button" className="btn small secondary" onClick={() => startEdit(h)} aria-label={`Edit ${h.nickname ?? h.street}`}>Edit</button>
                <button type="button" className="btn small ghost" onClick={() => void onRemove(h)} aria-label={`Remove ${h.nickname ?? h.street}`}>Remove</button>
              </div>
            </article>
          ))}
        </div>
      ) : (
        <div className="empty">
          <h2>No homes yet</h2>
          <p className="muted">Add a home so we can check service availability and price your plan.</p>
        </div>
      )}
      {showForm ? formCard : (
        <p style={{ marginTop: '1.5rem' }}><button type="button" className="btn" onClick={startAdd}>Add a home</button></p>
      )}
    </section>
  );
}
