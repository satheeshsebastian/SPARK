import { useCallback, useEffect, useState } from 'react';
import { Link, Navigate, useParams } from 'react-router-dom';
import { formatMoney } from './Packages';
import type { Money, QuoteLineData } from './PlanTiers';
import { LoadingState, UnauthorizedError, authHeaders } from './Profile';

export interface AppliedDiscountData {
  ruleId: string;
  name: string;
  type: string;
  percent: number;
  savings: Money;
  appliedTo: string[];
}

/** The discount-applied summary (`POST /pricing/summary`); the UI only displays these figures (AC-046, AC-049). */
export interface PricingSummaryData {
  quoteId: string;
  lines: (QuoteLineData & { lineId: string })[];
  subtotal: Money;
  discounts: AppliedDiscountData[];
  discountTotal: Money;
  cap: { maxDiscountPct: number; amount: Money };
  capApplied: boolean;
  totalDue: Money;
}

export type SummaryOutcome = { status: 'ok'; summary: PricingSummaryData } | { status: 'rejected'; message: string };

export interface PricingSummaryApi {
  load: (quoteId: string) => Promise<SummaryOutcome>;
}

export const defaultPricingSummaryApi: PricingSummaryApi = {
  async load(quoteId) {
    const planId = sessionStorage.getItem('spark.planId');
    const res = await fetch('/api/v1/pricing/summary', {
      method: 'POST',
      headers: authHeaders({ 'Content-Type': 'application/json' }),
      body: JSON.stringify(planId ? { quoteId, planId } : { quoteId }),
    });
    if (res.status === 401) throw new UnauthorizedError();
    if (res.ok) return { status: 'ok', summary: (await res.json()) as PricingSummaryData };
    if (res.status === 404 || res.status === 422) {
      const b = (await res.json().catch(() => ({}))) as { message?: string };
      return { status: 'rejected', message: b.message ?? 'The price changed since you last looked.' };
    }
    throw new Error('Could not load the price summary');
  },
};

type State =
  | { view: 'loading' }
  | { view: 'default'; summary: PricingSummaryData }
  | { view: 'error'; message: string }
  | { view: 'signedOut' };

const pct = (n: number) => `${Number.isInteger(n) ? n : n.toFixed(2)}%`;

function partRows(line: QuoteLineData) {
  const rows: { label: string; amount: number }[] = [];
  const interior = line.parts.find((p) => p.kind === 'INTERIOR');
  const exterior = line.parts.find((p) => p.kind === 'EXTERIOR');
  const tier = line.tier.charAt(0) + line.tier.slice(1).toLowerCase();
  if (interior) {
    rows.push({ label: `Interior, ${tier} (${interior.includedRooms ?? 0} rooms included)`, amount: interior.base.minor });
    if ((interior.extraRooms ?? 0) > 0)
      rows.push({ label: `Extra room (${interior.extraRooms} x ${formatMoney((interior.extraRoomsTotal?.minor ?? 0) / (interior.extraRooms ?? 1))})`, amount: interior.extraRoomsTotal?.minor ?? 0 });
  }
  if (exterior) rows.push({ label: `Exterior, ${tier}`, amount: exterior.total.minor });
  if (line.addOns.length > 0) rows.push({ label: `Add-ons: ${line.addOns.map((a) => a.name).join(', ')}`, amount: line.addOns.reduce((n, a) => n + a.total.minor, 0) });
  return rows;
}

/** SCR-018 Price summary and discounts: every applied discount by name with its savings, the cap and the total (states: default, error). AC-046..AC-049. */
export function PricingSummary({ api = defaultPricingSummaryApi }: { api?: PricingSummaryApi }) {
  const { quoteId = '' } = useParams();
  const [state, setState] = useState<State>({ view: 'loading' });
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    let cancelled = false;
    api.load(quoteId).then(
      (r) => {
        if (cancelled) return;
        setState(r.status === 'ok' ? { view: 'default', summary: r.summary } : { view: 'error', message: r.message });
      },
      (e: unknown) => {
        if (cancelled) return;
        setState(e instanceof UnauthorizedError ? { view: 'signedOut' } : { view: 'error', message: 'We could not load the price. Try again.' });
      },
    );
    return () => {
      cancelled = true;
    };
  }, [api, quoteId, attempt]);

  const retry = useCallback(() => {
    setState({ view: 'loading' });
    setAttempt((n) => n + 1);
  }, []);

  if (state.view === 'signedOut') return <Navigate to="/signin" replace />;
  if (state.view === 'loading') return <LoadingState label="Price summary: loading state" text="Loading your price..." />;
  if (state.view === 'error')
    return (
      <section aria-label="Price summary: error state">
        <div className="alert error" role="alert">
          <div>
            <strong>Something went wrong.</strong> {state.message}{' '}
            <Link className="btn small" to="/plan-builder">Review package</Link>{' '}
            <button type="button" className="btn small secondary" onClick={retry}>Try again</button>
          </div>
        </div>
      </section>
    );

  const s = state.summary;
  const discountPct = s.subtotal.minor > 0 ? (s.discountTotal.minor / s.subtotal.minor) * 100 : 0;
  const caption = s.capApplied
    ? `Cap applied: discounts are limited to ${pct(s.cap.maxDiscountPct)} of the subtotal`
    : `Discounts total ${pct(Math.round(discountPct * 100) / 100)}: within the ${pct(s.cap.maxDiscountPct)} cap`;

  return (
    <section aria-label="Price summary: default state">
      <h1>Price summary</h1>
      <div className="layout-2">
        <div className="stack">
          {s.lines.map((line) => (
            <section className="card" key={line.lineId} aria-label={line.package}>
              <h2>{line.package}</h2>
              <div className="table-wrap" role="region" aria-label={`Price lines for ${line.package}`} tabIndex={0}>
                <table>
                  <caption className="visually-hidden">Price lines for {line.package}</caption>
                  <thead>
                    <tr><th scope="col">Line</th><th scope="col">Amount</th></tr>
                  </thead>
                  <tbody>
                    {partRows(line).map((r) => (
                      <tr key={r.label}><th scope="row">{r.label}</th><td>{formatMoney(r.amount)}</td></tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </section>
          ))}
          <section className="card" aria-label="Totals">
            <div className="table-wrap" role="region" aria-label="Price totals" tabIndex={0}>
              <table>
                <caption className="visually-hidden">Price totals</caption>
                <tbody>
                  <tr><th scope="row">Subtotal</th><td><strong>{formatMoney(s.subtotal.minor)}</strong></td></tr>
                  {s.discounts.map((d) => (
                    <tr key={d.ruleId}><th scope="row">{d.name} ({pct(d.percent)})</th><td>-{formatMoney(d.savings.minor)}</td></tr>
                  ))}
                  <tr><th scope="row" role="status">{caption}</th><td>{s.capApplied ? `-${formatMoney(s.discountTotal.minor)}` : ''}</td></tr>
                  <tr><th scope="row">Estimated tax (set at checkout)</th><td>Set at checkout</td></tr>
                  <tr><th scope="row">Total</th><td><strong>{formatMoney(s.totalDue.minor)}</strong></td></tr>
                </tbody>
              </table>
            </div>
            <p className="small muted">Prices are server-calculated; this snapshot is stored with the order once it is confirmed.</p>
          </section>
        </div>
        <aside className="card" aria-label="Next steps">
          <Link className="btn" to="/cart">Add to cart</Link>
          <p className="small"><Link to="/checkout">Go straight to checkout</Link></p>
        </aside>
      </div>
    </section>
  );
}
