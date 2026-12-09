import { useState } from 'react';
import { Navigate, useNavigate, useParams } from 'react-router-dom';
import { PartToggle } from '../components/PartToggle';
import { formatMoney } from './Packages';
import { LoadFailed, TierChoice, defaultPlanConfigureApi, useConfigure, type PlanConfigureApi } from './PlanConfigure';
import { QuotePanel, defaultQuoteApi, readAddOnPicks, useLiveQuote, writeAddOnPicks, type QuoteApi } from './PlanTiers';
import { LoadingState } from './Profile';

/** SCR-016 Add-ons: optional catalog items with a quantity, each priced as its own line (states: default, empty). AC-041, AC-042, AC-043. */
export function PlanAddOns({ api = defaultPlanConfigureApi, quoteApi = defaultQuoteApi }: { api?: PlanConfigureApi; quoteApi?: QuoteApi }) {
  const { lineId = '' } = useParams();
  const s = useConfigure(api);
  const [picks, setPicks] = useState<Record<string, number>>(() => readAddOnPicks(lineId));
  const live = useLiveQuote(quoteApi, s.ctx, s.draft, picks);
  const navigate = useNavigate();

  if (s.signedOut || live.signedOut) return <Navigate to="/signin" replace />;
  if (s.view === 'loading') return <LoadingState label="Add-ons: loading state" text="Loading add-ons..." />;
  if (s.view === 'error' || !s.ctx || !s.draft) return <LoadFailed label="Add-ons: error state" retry={s.retry} />;

  const { detail } = s.ctx;
  const draft = s.draft;

  function change(next: Record<string, number>) {
    setPicks(next);
    writeAddOnPicks(lineId, next);
  }

  function toggle(id: string, on: boolean) {
    const next = { ...picks };
    if (on) next[id] = 1;
    else delete next[id];
    change(next);
  }

  async function next() {
    if (await s.save()) navigate('/plan-builder');
  }

  if (detail.addOns.length === 0) {
    return (
      <section aria-label="Add-ons: empty state">
        <div className="empty card">
          <svg className="art" viewBox="0 0 160 100" role="img" aria-label="Decorative empty-state illustration">
            <rect width="160" height="100" rx="12" fill="var(--accent-soft)" />
            <polygon points="80,18 88,44 116,44 94,60 102,86 80,70 58,86 66,60 44,44 72,44" fill="var(--color-gold)" />
          </svg>
          <h2>No add-ons for this package</h2>
          <p className="muted">This package has no optional add-ons right now.</p>
          <button type="button" className="btn" disabled={s.busy} onClick={() => void next()}>Continue to price</button>
        </div>
      </section>
    );
  }

  return (
    <section aria-label="Add-ons: default state">
      <h1>Add-ons</h1>
      {s.notice && (
        <div className={s.notice.kind === 'error' ? 'alert error' : 'alert info'} role={s.notice.kind === 'error' ? 'alert' : 'status'}>
          <div><strong>{s.notice.title}</strong> {s.notice.text}</div>
        </div>
      )}
      <div className="layout-2">
        <div className="stack">
          <fieldset className="card">
            <legend>Optional add-ons (extra catalog items)</legend>
            {detail.addOns.map((a) => {
              const qty = picks[a.id];
              return (
                <div className="row between" key={a.id}>
                  <label>
                    <input type="checkbox" checked={qty !== undefined} onChange={(e) => toggle(a.id, e.target.checked)} /> {a.name}
                  </label>
                  <span className="row">
                    {qty !== undefined && (
                      <label className="small">
                        <span className="visually-hidden">Quantity of {a.name}</span>
                        <input
                          type="number"
                          inputMode="numeric"
                          min={1}
                          max={a.maxQuantity}
                          value={qty}
                          aria-describedby={`max-${a.id}`}
                          onChange={(e) => change({ ...picks, [a.id]: Math.max(1, Math.trunc(Number(e.target.value)) || 1) })}
                        />
                      </label>
                    )}
                    <span className="price">{formatMoney(a.price)}</span>
                    <span id={`max-${a.id}`} className="small muted">max {a.maxQuantity}</span>
                  </span>
                </div>
              );
            })}
          </fieldset>

          <TierChoice detail={detail} draft={draft} onChange={(tierId) => s.patch({ tierId })} />
          <PartToggle value={draft.part} onChange={(part) => s.patch({ part })} />
        </div>
        <QuotePanel detail={detail} live={live}>
          <button type="button" className="btn" disabled={s.busy || live.problem !== null} onClick={() => void next()}>Review price</button>
        </QuotePanel>
      </div>
    </section>
  );
}
