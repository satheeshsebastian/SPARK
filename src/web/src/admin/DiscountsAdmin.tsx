import { useEffect, useId, useState, type FormEvent } from 'react';
import { Link } from 'react-router-dom';
import { call, loadConfig, longDate, saveConfig, todayUtc, type ConfigSave, type Guarded, type PricingConfigBody, type PricingConfigView } from './PricingAdmin';

export interface DiscountRuleRow {
  id: string;
  name: string;
  type: string;
  value: number;
  minCount: number;
  validTo: string;
  priority: number;
}

export interface DiscountsApi {
  load: () => Promise<Guarded<{ view: PricingConfigView; rules: DiscountRuleRow[] }>>;
  save: (body: PricingConfigBody) => Promise<ConfigSave>;
}

export const defaultApi: DiscountsApi = {
  load: async () => {
    const config = await loadConfig();
    if (config.kind !== 'ok') return config;
    const { status, json } = await call('GET', '/api/v1/admin/discount-rules');
    const rules = (json as { rules?: { id: string; name: string; type: string; value: number; eligibility?: { minCount?: number }; validTo: string; priority: number }[] } | null)?.rules;
    if (status !== 200 || !rules) throw new Error(`Unexpected status ${status}`);
    return {
      kind: 'ok',
      value: {
        view: config.value,
        rules: rules.map((r) => ({ id: r.id, name: r.name, type: r.type, value: r.value, minCount: r.eligibility?.minCount ?? 0, validTo: r.validTo, priority: r.priority })),
      },
    };
  },
  save: saveConfig,
};

const ELIGIBILITY: Record<string, string> = {
  FIRST_TIME: 'New customers',
  MULTI_SEASON: 'Seasons',
  MULTI_YEAR: 'Seasons in years',
  MULTI_HOME: 'Homes',
  PROMO: 'Any',
};

const eligibilityText = (r: DiscountRuleRow) =>
  r.minCount > 0 ? `${r.minCount}+ ${r.type === 'MULTI_HOME' ? 'homes' : r.type === 'MULTI_YEAR' ? 'years' : 'seasons'}` : ELIGIBILITY[r.type] ?? 'Any';

type State = { kind: 'loading' } | { kind: 'error' } | { kind: 'forbidden' } | { kind: 'unauthenticated' } | { kind: 'ok'; view: PricingConfigView; rules: DiscountRuleRow[] };

/** SCR-058 Discounts and cap (states: default, error; plus loading and the forbidden/unauthenticated guards). */
export function DiscountsAdmin({ api = defaultApi }: { api?: DiscountsApi }) {
  const uid = useId();
  const [state, setState] = useState<State>({ kind: 'loading' });
  const [cap, setCap] = useState('');
  const [eligible, setEligible] = useState<Record<string, boolean>>({});
  const [saving, setSaving] = useState(false);
  const [message, setMessage] = useState<{ kind: 'ok' | 'error'; text: string } | null>(null);

  useEffect(() => {
    let cancelled = false;
    api
      .load()
      .then((r) => {
        if (cancelled) return;
        if (r.kind === 'ok') {
          setState({ kind: 'ok', view: r.value.view, rules: r.value.rules });
          setCap(String(r.value.view.active.discountCapPct));
          setEligible(Object.fromEntries(r.value.view.active.discountEligibility.map((e) => [e.ruleId, e.eligible])));
        } else setState(r);
      })
      .catch(() => !cancelled && setState({ kind: 'error' }));
    return () => {
      cancelled = true;
    };
  }, [api]);

  if (state.kind === 'loading') {
    return (
      <section data-state="loading" aria-label="Discounts and stacking cap: loading state">
        <div role="status" aria-live="polite" aria-busy="true">
          <p className="muted">Loading discounts...</p>
          <div className="skeleton" style={{ height: 28, width: '60%' }} />
          <div className="skeleton" style={{ height: 120 }} />
        </div>
      </section>
    );
  }

  if (state.kind === 'forbidden') {
    return (
      <section data-state="forbidden" aria-label="Discounts and stacking cap: forbidden state">
        <div className="empty">
          <h1>Not permitted (403)</h1>
          <p className="muted">Only a Central Admin can change discounts.</p>
        </div>
      </section>
    );
  }

  if (state.kind === 'unauthenticated' || state.kind === 'error') {
    return (
      <section data-state="error" aria-label="Discounts and stacking cap: error state">
        <h1>Discounts and cap</h1>
        <div className="alert error" role="alert">
          {state.kind === 'unauthenticated' ? (
            <div>Sign in to manage discounts. <Link to="/staff/signin">Staff sign-in</Link></div>
          ) : (
            <div><strong>Something went wrong.</strong> Could not load discounts.</div>
          )}
        </div>
      </section>
    );
  }

  const { view, rules } = state;
  const sorted = [...rules].sort((a, b) => a.priority - b.priority);

  const send = async (body: PricingConfigBody, success: string) => {
    if (saving) return;
    setSaving(true);
    try {
      const r = await api.save(body);
      if (r.kind === 'ok') {
        setState({ kind: 'ok', view: { active: r.config, versions: [...view.versions, { version: r.config.version, effectiveFrom: body.effectiveFrom }] }, rules });
        setCap(String(r.config.discountCapPct));
        setMessage({ kind: 'ok', text: success });
      } else if (r.kind === 'invalid') {
        setMessage({ kind: 'error', text: Object.values(r.errors)[0] ?? 'Check the highlighted fields.' });
      } else if (r.kind === 'forbidden') {
        setMessage({ kind: 'error', text: 'You do not have permission to change discounts.' });
      } else if (r.kind === 'unauthenticated') {
        setMessage({ kind: 'error', text: 'Your session has expired. Sign in again.' });
      } else {
        setMessage({ kind: 'error', text: r.message });
      }
    } catch {
      setMessage({ kind: 'error', text: 'Something went wrong. Could not save.' });
    } finally {
      setSaving(false);
    }
  };

  const submitCap = (e: FormEvent) => {
    e.preventDefault();
    setMessage(null);
    const pct = Number(cap);
    if (cap.trim() === '' || !Number.isFinite(pct) || pct < 0 || pct > 100 || Math.round(pct * 100) / 100 !== pct) {
      setMessage({ kind: 'error', text: 'Cap must be between 0 and 100.' });
      return;
    }
    void send({ effectiveFrom: todayUtc(), discountCapPct: pct }, 'Cap saved. Effective immediately for new carts. Audit entry created.');
  };

  const submitEligibility = () => {
    setMessage(null);
    void send(
      { effectiveFrom: todayUtc(), discountEligibility: sorted.map((r) => ({ ruleId: r.id, eligible: eligible[r.id] ?? true })) },
      'Eligibility saved. Effective immediately for new carts. Audit entry created.',
    );
  };

  return (
    <section data-state="default" aria-label="Discounts and stacking cap: default state">
      <h1>Discounts and cap</h1>
      <div className="row between card flat" style={{ marginBottom: '1rem' }}>
        <span className="small">Scope: <strong>All locations</strong> - signed in as Central Admin</span>
      </div>
      <form className="card" style={{ maxWidth: 520 }} onSubmit={submitCap} noValidate>
        <div className="field">
          <label htmlFor={`${uid}-cap`}>Discount cap (% of subtotal)</label>
          <input id={`${uid}-cap`} name="dc-cap" type="number" step="0.01" value={cap} aria-describedby={`${uid}-cap-h`} onChange={(e) => setCap(e.target.value)} />
          <span className="hint" id={`${uid}-cap-h`}>All eligible discounts stack up to this cap.</span>
        </div>
        <button className="btn" type="submit" disabled={saving}>{saving ? 'Saving...' : 'Save cap'}</button>
      </form>
      {message?.kind === 'ok' && (
        <div id="dc-ok" tabIndex={-1}>
          <div className="alert success" role="status">{message.text}</div>
        </div>
      )}
      {message?.kind === 'error' && <div className="alert error" role="alert" style={{ marginTop: '1rem' }}>{message.text}</div>}
      {sorted.length === 0 ? (
        <div className="empty card" style={{ marginTop: '1rem' }}>
          <h2>No discount rules yet</h2>
          <p className="muted">Rules appear here once they are created.</p>
        </div>
      ) : (
        <>
          <div className="table-wrap" role="region" aria-label="Rules (applied in ascending priority)" tabIndex={0}>
            <table>
              <caption>Rules (applied in ascending priority)</caption>
              <thead>
                <tr>
                  <th scope="col" className="num">Priority</th>
                  <th scope="col">Rule</th>
                  <th scope="col">Value</th>
                  <th scope="col">Eligibility</th>
                  <th scope="col">Eligible</th>
                  <th scope="col">Expires</th>
                </tr>
              </thead>
              <tbody>
                {sorted.map((r) => (
                  <tr key={r.id}>
                    <td className="num">{r.priority}</td>
                    <td>{r.name}</td>
                    <td>{r.value}%</td>
                    <td>{eligibilityText(r)}</td>
                    <td>
                      <input
                        type="checkbox"
                        aria-label={`${r.name} eligible`}
                        checked={eligible[r.id] ?? true}
                        onChange={(e) => setEligible({ ...eligible, [r.id]: e.target.checked })}
                      />
                    </td>
                    <td>{r.validTo ? longDate(r.validTo) : '-'}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <button className="btn secondary" type="button" style={{ marginTop: '1rem' }} disabled={saving} onClick={submitEligibility}>Save eligibility</button>
        </>
      )}
      <nav className="next-panel" aria-label="Next steps in the flow">
        <ul><li><Link to="/admin/loyalty">Loyalty rules</Link></li></ul>
      </nav>
    </section>
  );
}
