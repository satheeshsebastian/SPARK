import { useEffect, useId, useState, type FormEvent } from 'react';
import { Link } from 'react-router-dom';
import { STAFF_SESSION_KEY } from './StaffSignIn';

export interface PricingConfigDto {
  version: number;
  effectiveFrom: string | null;
  giftTerms: string;
  discountCapPct: number;
  addOnPrices: { addOnId: string; price: number }[];
  fees: { code: string; amount: number }[];
  discountEligibility: { ruleId: string; eligible: boolean }[];
  loyaltyRates: { tierCode: string; earnRate: number }[];
}

export interface PricingConfigView {
  active: PricingConfigDto;
  versions: { version: number; effectiveFrom: string }[];
}

/** Sections sent by a screen; a section left out keeps the value of the latest version. */
export interface PricingConfigBody {
  effectiveFrom: string;
  giftTerms?: string;
  addOnPrices?: { addOnId: string; price: number }[];
  fees?: { code: string; amount: number }[];
  discountCapPct?: number;
  discountEligibility?: { ruleId: string; eligible: boolean }[];
  loyaltyRates?: { tierCode: string; earnRate: number }[];
}

export type Guarded<T> = { kind: 'ok'; value: T } | { kind: 'forbidden' } | { kind: 'unauthenticated' };

export type ConfigSave =
  | { kind: 'ok'; config: PricingConfigDto; auditEntryId: string }
  | { kind: 'invalid'; errors: Record<string, string> }
  | { kind: 'rateOrder'; message: string }
  | { kind: 'forbidden' }
  | { kind: 'unauthenticated' };

export interface AddOnRow {
  id: string;
  name: string;
  price: number;
}

export interface PricingApi {
  load: () => Promise<Guarded<{ view: PricingConfigView; addOns: AddOnRow[] }>>;
  save: (body: PricingConfigBody) => Promise<ConfigSave>;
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

/** Authenticated staff call shared by the pricing, discounts, loyalty and audit screens. */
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

export async function loadConfig(): Promise<Guarded<PricingConfigView>> {
  const { status, json } = await call('GET', '/api/v1/admin/pricing/config');
  if (status === 403) return { kind: 'forbidden' };
  if (status === 401) return { kind: 'unauthenticated' };
  const view = json as PricingConfigView | null;
  if (status !== 200 || !view?.active) throw new Error(`Unexpected status ${status}`);
  return { kind: 'ok', value: view };
}

export async function saveConfig(body: PricingConfigBody): Promise<ConfigSave> {
  const { status, json } = await call('PUT', '/api/v1/admin/pricing/config', body);
  const j = (json ?? {}) as Record<string, unknown>;
  if (status === 200) return { kind: 'ok', config: j.config as PricingConfigDto, auditEntryId: String(j.auditEntryId ?? '') };
  if (status === 400) return { kind: 'invalid', errors: (j.errors ?? {}) as Record<string, string> };
  if (status === 422) return { kind: 'rateOrder', message: String(j.message ?? 'A higher tier cannot earn fewer points than a lower tier.') };
  if (status === 403) return { kind: 'forbidden' };
  if (status === 401) return { kind: 'unauthenticated' };
  throw new Error(`Unexpected status ${status}`);
}

export const defaultApi: PricingApi = {
  load: async () => {
    const config = await loadConfig();
    if (config.kind !== 'ok') return config;
    const [a, i] = await Promise.all([call('GET', '/api/v1/admin/addons'), call('GET', '/api/v1/admin/items')]);
    const addOns = (a.json as { addOns?: { id: string; catalogItemId: string; price: number }[] } | null)?.addOns;
    const items = (i.json as { items?: { id: string; name: string }[] } | null)?.items;
    if (a.status !== 200 || i.status !== 200 || !addOns || !items) throw new Error('Unexpected status');
    const names = new Map(items.map((x) => [x.id, x.name]));
    return {
      kind: 'ok',
      value: { view: config.value, addOns: addOns.map((x) => ({ id: x.id, name: names.get(x.catalogItemId) ?? 'Add-on', price: x.price })) },
    };
  },
  save: saveConfig,
};

const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];

/** "2027-01-02" -> "Jan 2, 2027" without any timezone conversion. */
export function longDate(iso: string): string {
  const [y, m, d] = iso.split('-').map(Number);
  return `${MONTHS[m - 1] ?? ''} ${d}, ${y}`;
}

/** The current UTC day, the day the server treats as today. */
export const todayUtc = () => new Date().toISOString().slice(0, 10);

/** "45.00" -> 4500 minor units; null when it is not a non-negative amount with at most two decimals. */
export function parseDollars(text: string, allowZero: boolean): number | null {
  const t = text.trim();
  if (!/^\d+(\.\d{1,2})?$/.test(t)) return null;
  const minor = Math.round(Number(t) * 100);
  return minor === 0 && !allowZero ? null : minor;
}

export const dollars = (minor: number) => (minor / 100).toFixed(2);

type State = { kind: 'loading' } | { kind: 'error' } | { kind: 'forbidden' } | { kind: 'unauthenticated' } | { kind: 'ok'; view: PricingConfigView; addOns: AddOnRow[] };

/** SCR-057 Prices and gift terms (states: default, forbidden; plus loading and error). */
export function PricingAdmin({ api = defaultApi }: { api?: PricingApi }) {
  const uid = useId();
  const [state, setState] = useState<State>({ kind: 'loading' });
  const [effective, setEffective] = useState(todayUtc());
  const [gift, setGift] = useState('');
  const [prices, setPrices] = useState<Record<string, string>>({});
  const [fees, setFees] = useState<Record<string, string>>({});
  const [newFee, setNewFee] = useState({ code: '', amount: '' });
  const [saving, setSaving] = useState(false);
  const [message, setMessage] = useState<{ kind: 'ok' | 'error'; text: string } | null>(null);

  const fill = (view: PricingConfigView, addOns: AddOnRow[]) => {
    const cfg = view.active;
    setGift(cfg.giftTerms);
    setPrices(Object.fromEntries(addOns.map((a) => [a.id, dollars(cfg.addOnPrices.find((p) => p.addOnId === a.id)?.price ?? a.price)])));
    setFees(Object.fromEntries(cfg.fees.map((f) => [f.code, dollars(f.amount)])));
  };

  useEffect(() => {
    let cancelled = false;
    api
      .load()
      .then((r) => {
        if (cancelled) return;
        if (r.kind === 'ok') {
          setState({ kind: 'ok', view: r.value.view, addOns: r.value.addOns });
          fill(r.value.view, r.value.addOns);
        } else setState(r);
      })
      .catch(() => !cancelled && setState({ kind: 'error' }));
    return () => {
      cancelled = true;
    };
  }, [api]);

  if (state.kind === 'loading') {
    return (
      <section data-state="loading" aria-label="Prices and gift terms: loading state">
        <div role="status" aria-live="polite" aria-busy="true">
          <p className="muted">Loading prices...</p>
          <div className="skeleton" style={{ height: 28, width: '60%' }} />
          <div className="skeleton" style={{ height: 120 }} />
        </div>
      </section>
    );
  }

  if (state.kind === 'forbidden') {
    return (
      <section data-state="forbidden" aria-label="Prices and gift terms: forbidden state">
        <div className="empty">
          <h1>Not permitted (403)</h1>
          <p className="muted">Only a Central Admin can change prices.</p>
        </div>
      </section>
    );
  }

  if (state.kind === 'unauthenticated' || state.kind === 'error') {
    return (
      <section data-state="error" aria-label="Prices and gift terms: error state">
        <h1>Prices and gift terms</h1>
        <div className="alert error" role="alert">
          {state.kind === 'unauthenticated' ? (
            <div>Sign in to manage prices. <Link to="/staff/signin">Staff sign-in</Link></div>
          ) : (
            <div><strong>Something went wrong.</strong> Could not load prices.</div>
          )}
        </div>
      </section>
    );
  }

  const { view, addOns } = state;
  const cfg = view.active;
  const feeCodes = Object.keys(fees);

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    if (saving) return;
    setMessage(null);
    if (!effective) return setMessage({ kind: 'error', text: 'Enter the effective date.' });
    const addOnPrices: { addOnId: string; price: number }[] = [];
    for (const a of addOns) {
      const minor = parseDollars(prices[a.id] ?? '', false);
      if (minor === null) return setMessage({ kind: 'error', text: `Enter a price above zero for ${a.name}, for example 45.00.` });
      addOnPrices.push({ addOnId: a.id, price: minor });
    }
    const feeList: { code: string; amount: number }[] = [];
    for (const code of feeCodes) {
      const minor = parseDollars(fees[code], true);
      if (minor === null) return setMessage({ kind: 'error', text: `Enter an amount for ${code}, for example 15.00.` });
      feeList.push({ code, amount: minor });
    }
    if (newFee.code.trim() || newFee.amount.trim()) {
      const minor = parseDollars(newFee.amount, true);
      if (!/^[A-Za-z][A-Za-z0-9_]{0,39}$/.test(newFee.code.trim()) || minor === null)
        return setMessage({ kind: 'error', text: 'Enter a fee code like SERVICE_FEE and an amount like 15.00.' });
      feeList.push({ code: newFee.code.trim().toUpperCase(), amount: minor });
    }
    setSaving(true);
    try {
      const r = await api.save({ effectiveFrom: effective, giftTerms: gift, addOnPrices, fees: feeList });
      if (r.kind === 'ok') {
        const next = { active: r.config, versions: [...view.versions, { version: r.config.version, effectiveFrom: effective }] };
        setState({ kind: 'ok', view: next, addOns: addOns.map((a) => ({ ...a, price: r.config.addOnPrices.find((p) => p.addOnId === a.id)?.price ?? a.price })) });
        setFees(Object.fromEntries(r.config.fees.map((f) => [f.code, dollars(f.amount)])));
        setNewFee({ code: '', amount: '' });
        setMessage({
          kind: 'ok',
          text: `Version ${r.config.version} saved, effective ${longDate(effective)}. Confirmed orders keep their original prices and terms. Audit entry created.`,
        });
      } else if (r.kind === 'invalid') {
        setMessage({ kind: 'error', text: Object.values(r.errors)[0] ?? 'Check the highlighted fields.' });
      } else if (r.kind === 'forbidden') {
        setMessage({ kind: 'error', text: 'You do not have permission to change prices.' });
      } else if (r.kind === 'unauthenticated') {
        setMessage({ kind: 'error', text: 'Your session has expired. Sign in again.' });
      } else {
        setMessage({ kind: 'error', text: r.message });
      }
    } catch {
      setMessage({ kind: 'error', text: 'Something went wrong. Could not save the prices.' });
    } finally {
      setSaving(false);
    }
  };

  return (
    <section data-state="default" aria-label="Prices and gift terms: default state">
      <h1>Prices and gift terms</h1>
      <div className="row between card flat" style={{ marginBottom: '1rem' }}>
        <span className="small">Scope: <strong>All locations</strong> - signed in as Central Admin</span>
      </div>
      <div className="table-wrap" role="region" aria-label={`Add-on and fee prices (active version ${cfg.version})`} tabIndex={0}>
        <table>
          <caption>Add-on and fee prices (active version {cfg.version})</caption>
          <thead>
            <tr>
              <th scope="col">Item</th>
              <th scope="col" className="num">Price</th>
            </tr>
          </thead>
          <tbody>
            {addOns.map((a) => (
              <tr key={a.id}>
                <td>{a.name}</td>
                <td className="num">${dollars(a.price)}</td>
              </tr>
            ))}
            {cfg.fees.map((f) => (
              <tr key={f.code}>
                <td>{f.code}</td>
                <td className="num">${dollars(f.amount)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <form className="card" style={{ marginTop: '1rem', maxWidth: 560 }} onSubmit={submit} noValidate>
        <div className="field">
          <label htmlFor={`${uid}-eff`}>New version effective date</label>
          <input id={`${uid}-eff`} name="pr-eff" type="date" min={todayUtc()} value={effective} onChange={(e) => setEffective(e.target.value)} />
        </div>
        {addOns.map((a) => (
          <div className="field" key={a.id}>
            <label htmlFor={`${uid}-a-${a.id}`}>{a.name} price (USD)</label>
            <input id={`${uid}-a-${a.id}`} inputMode="decimal" value={prices[a.id] ?? ''} onChange={(e) => setPrices({ ...prices, [a.id]: e.target.value })} />
          </div>
        ))}
        {feeCodes.map((code) => (
          <div className="field" key={code}>
            <label htmlFor={`${uid}-f-${code}`}>{code} (USD)</label>
            <input id={`${uid}-f-${code}`} inputMode="decimal" value={fees[code]} onChange={(e) => setFees({ ...fees, [code]: e.target.value })} />
          </div>
        ))}
        <div className="field">
          <label htmlFor={`${uid}-nfc`}>New fee code</label>
          <input id={`${uid}-nfc`} value={newFee.code} placeholder="SERVICE_FEE" onChange={(e) => setNewFee({ ...newFee, code: e.target.value })} />
        </div>
        <div className="field">
          <label htmlFor={`${uid}-nfa`}>New fee amount (USD)</label>
          <input id={`${uid}-nfa`} inputMode="decimal" value={newFee.amount} onChange={(e) => setNewFee({ ...newFee, amount: e.target.value })} />
        </div>
        <div className="field">
          <label htmlFor={`${uid}-gift`}>Gift terms text</label>
          <textarea id={`${uid}-gift`} value={gift} onChange={(e) => setGift(e.target.value)} />
        </div>
        <button className="btn" type="submit" disabled={saving}>{saving ? 'Saving...' : 'Save new version'}</button>
      </form>
      {message?.kind === 'ok' && (
        <div id="pr-ok" tabIndex={-1}>
          <div className="alert success" role="status">{message.text}</div>
        </div>
      )}
      {message?.kind === 'error' && <div className="alert error" role="alert" style={{ marginTop: '1rem' }}>{message.text}</div>}
      <nav className="next-panel" aria-label="Next steps in the flow">
        <ul><li><Link to="/admin/discounts">Discounts and cap</Link></li></ul>
      </nav>
    </section>
  );
}
