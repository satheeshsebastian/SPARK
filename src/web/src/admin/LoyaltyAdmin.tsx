import { useEffect, useId, useState, type FormEvent } from 'react';
import { Link } from 'react-router-dom';
import { loadConfig, saveConfig, todayUtc, type ConfigSave, type Guarded, type PricingConfigBody, type PricingConfigView } from './PricingAdmin';

export interface LoyaltyApi {
  load: () => Promise<Guarded<PricingConfigView>>;
  save: (body: PricingConfigBody) => Promise<ConfigSave>;
}

export const defaultApi: LoyaltyApi = { load: loadConfig, save: saveConfig };

const TIERS = [
  { code: 'ESSENTIAL', label: 'Essential', key: 'ly-e' },
  { code: 'SIGNATURE', label: 'Signature', key: 'ly-s' },
  { code: 'PREMIUM', label: 'Premium', key: 'ly-p' },
] as const;

type State = { kind: 'loading' } | { kind: 'error' } | { kind: 'forbidden' } | { kind: 'unauthenticated' } | { kind: 'ok'; view: PricingConfigView };

/** SCR-059 Loyalty rules, points per dollar by tier (states: default, error; plus loading and the forbidden/unauthenticated guards). */
export function LoyaltyAdmin({ api = defaultApi }: { api?: LoyaltyApi }) {
  const uid = useId();
  const [state, setState] = useState<State>({ kind: 'loading' });
  const [rates, setRates] = useState<Record<string, string>>({});
  const [effective, setEffective] = useState(todayUtc());
  const [saving, setSaving] = useState(false);
  const [message, setMessage] = useState<{ kind: 'ok' | 'error'; text: string } | null>(null);

  const fill = (view: PricingConfigView) =>
    setRates(Object.fromEntries(TIERS.map((t) => [t.code, String(view.active.loyaltyRates.find((r) => r.tierCode === t.code)?.earnRate ?? '')])));

  useEffect(() => {
    let cancelled = false;
    api
      .load()
      .then((r) => {
        if (cancelled) return;
        if (r.kind === 'ok') {
          setState({ kind: 'ok', view: r.value });
          fill(r.value);
        } else setState(r);
      })
      .catch(() => !cancelled && setState({ kind: 'error' }));
    return () => {
      cancelled = true;
    };
  }, [api]);

  if (state.kind === 'loading') {
    return (
      <section data-state="loading" aria-label="Loyalty rules (tier points): loading state">
        <div role="status" aria-live="polite" aria-busy="true">
          <p className="muted">Loading loyalty rules...</p>
          <div className="skeleton" style={{ height: 28, width: '60%' }} />
          <div className="skeleton" style={{ height: 120 }} />
        </div>
      </section>
    );
  }

  if (state.kind === 'forbidden') {
    return (
      <section data-state="forbidden" aria-label="Loyalty rules (tier points): forbidden state">
        <div className="empty">
          <h1>Not permitted (403)</h1>
          <p className="muted">Only a Central Admin can change loyalty rules.</p>
        </div>
      </section>
    );
  }

  if (state.kind === 'unauthenticated' || state.kind === 'error') {
    return (
      <section data-state="error" aria-label="Loyalty rules (tier points): error state">
        <h1>Loyalty rules</h1>
        <div className="alert error" role="alert">
          {state.kind === 'unauthenticated' ? (
            <div>Sign in to manage loyalty rules. <Link to="/staff/signin">Staff sign-in</Link></div>
          ) : (
            <div><strong>Something went wrong.</strong> Could not load loyalty rules.</div>
          )}
        </div>
      </section>
    );
  }

  const { view } = state;

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    if (saving) return;
    setMessage(null);
    const parsed: Record<string, number> = {};
    for (const t of TIERS) {
      const n = Number(rates[t.code]);
      if (!rates[t.code]?.trim() || !Number.isFinite(n) || n < 0 || n > 100 || Math.round(n * 10000) / 10000 !== n) {
        setMessage({ kind: 'error', text: `Enter points per dollar from 0 to 100 for ${t.label}.` });
        return;
      }
      parsed[t.code] = n;
    }
    if (parsed.SIGNATURE < parsed.ESSENTIAL || parsed.PREMIUM < parsed.SIGNATURE) {
      const [low, high] = parsed.SIGNATURE < parsed.ESSENTIAL ? (['Essential', 'Signature'] as const) : (['Signature', 'Premium'] as const);
      const lowVal = low === 'Essential' ? parsed.ESSENTIAL : parsed.SIGNATURE;
      const highVal = high === 'Signature' ? parsed.SIGNATURE : parsed.PREMIUM;
      setMessage({ kind: 'error', text: `A higher tier cannot earn fewer points than a lower tier (${high} ${highVal} is below ${low} ${lowVal}).` });
      return;
    }
    if (!effective) {
      setMessage({ kind: 'error', text: 'Enter the effective date.' });
      return;
    }
    setSaving(true);
    try {
      const r = await api.save({ effectiveFrom: effective, loyaltyRates: TIERS.map((t) => ({ tierCode: t.code, earnRate: parsed[t.code] })) });
      if (r.kind === 'ok') {
        setState({ kind: 'ok', view: { active: r.config, versions: [...view.versions, { version: r.config.version, effectiveFrom: effective }] } });
        setMessage({ kind: 'ok', text: 'Rates saved. They are placeholders you can change any time.' });
      } else if (r.kind === 'invalid') {
        setMessage({ kind: 'error', text: Object.values(r.errors)[0] ?? 'Check the highlighted fields.' });
      } else if (r.kind === 'forbidden') {
        setMessage({ kind: 'error', text: 'You do not have permission to change loyalty rules.' });
      } else if (r.kind === 'unauthenticated') {
        setMessage({ kind: 'error', text: 'Your session has expired. Sign in again.' });
      } else {
        setMessage({ kind: 'error', text: r.message });
      }
    } catch {
      setMessage({ kind: 'error', text: 'Something went wrong. Could not save the rates.' });
    } finally {
      setSaving(false);
    }
  };

  return (
    <section data-state="default" aria-label="Loyalty rules (tier points): default state">
      <h1>Loyalty rules</h1>
      <div className="row between card flat" style={{ marginBottom: '1rem' }}>
        <span className="small">Scope: <strong>All locations</strong> - signed in as Central Admin</span>
      </div>
      <form className="card" style={{ maxWidth: 560 }} onSubmit={submit} noValidate>
        <h2>Points per $ by tier</h2>
        {TIERS.map((t) => (
          <div className="field" key={t.code}>
            <label htmlFor={`${uid}-${t.key}`}>{t.label}</label>
            <input id={`${uid}-${t.key}`} name={t.key} type="number" step="0.01" value={rates[t.code] ?? ''} onChange={(e) => setRates({ ...rates, [t.code]: e.target.value })} />
          </div>
        ))}
        <div className="field">
          <label htmlFor={`${uid}-eff`}>Effective date</label>
          <input id={`${uid}-eff`} name="ly-eff" type="date" min={todayUtc()} value={effective} aria-describedby={`${uid}-eff-h`} onChange={(e) => setEffective(e.target.value)} />
          <span className="hint" id={`${uid}-eff-h`}>Applies only to orders completed on or after this date.</span>
        </div>
        <button className="btn" type="submit" disabled={saving}>{saving ? 'Saving...' : 'Save rates'}</button>
      </form>
      {message?.kind === 'ok' && (
        <div id="ly-ok" tabIndex={-1}>
          <div className="alert success" role="status">{message.text}</div>
        </div>
      )}
      {message?.kind === 'error' && <div className="alert error" role="alert" style={{ marginTop: '1rem' }}>{message.text}</div>}
      <nav className="next-panel" aria-label="Next steps in the flow">
        <ul><li><Link to="/admin/audit">Audit log</Link></li></ul>
      </nav>
    </section>
  );
}
