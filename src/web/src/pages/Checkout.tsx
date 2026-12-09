import { useCallback, useEffect, useRef, useState } from 'react';
import { Link, Navigate, useNavigate } from 'react-router-dom';
import { formatMoney } from './Packages';
import type { Money } from './PlanTiers';
import { LoadingState, UnauthorizedError, authHeaders } from './Profile';

export interface CheckoutItemData {
  kind: 'INTERIOR' | 'EXTRA_ROOMS' | 'EXTERIOR' | 'ADD_ON';
  label: string;
  qty: number | null;
  amount: Money;
}

export interface CheckoutLineData {
  lineId: string;
  packageName: string;
  description: string;
  serviceDate: string | null;
  items: CheckoutItemData[];
  price: Money;
}

export interface CheckoutSummaryData {
  validationId: string;
  lines: CheckoutLineData[];
  subtotal: Money;
  discounts: { ruleId: string; name: string; percent: number; savings: Money; capApplied: boolean }[];
  discountTotal: Money;
  capApplied: boolean;
  capPct: number;
  points: { applied: number; value: Money; balance: number };
  fees: Money;
  tax: { amount: Money; rate: number | null; jurisdiction: string | null; label: string };
  totalDue: Money;
  schedule: {
    required: boolean;
    accepted: boolean;
    renewalTerms: string;
    installments: { label: string; season: string; year: number; amount: Money }[];
  };
}

export interface CheckoutChangeData {
  kind: string;
  message: string;
}

/** What `POST /checkout/validate` can answer (contract cart-checkout v2). The UI only displays these server figures. */
export type ValidateResult =
  | { kind: 'ok'; summary: CheckoutSummaryData }
  | { kind: 'changed'; summary: CheckoutSummaryData; changes: CheckoutChangeData[]; message: string }
  | { kind: 'taxerror'; message: string }
  | { kind: 'blocked'; code: string; message: string };

export interface ValidateInput {
  previousValidationId: string | null;
  pointsToApply: number;
}

export interface CheckoutApi {
  validate: (input: ValidateInput) => Promise<ValidateResult>;
}

const STORAGE_KEY = 'spark.checkoutValidationId';
const POINTS_STEP = 500;

export const defaultCheckoutApi: CheckoutApi = {
  async validate(input) {
    const res = await fetch('/api/v1/checkout/validate', {
      method: 'POST',
      headers: authHeaders({ 'Content-Type': 'application/json' }),
      body: JSON.stringify({ previousValidationId: input.previousValidationId, pointsToApply: input.pointsToApply }),
    });
    if (res.status === 401) throw new UnauthorizedError();
    const body = (await res.json().catch(() => ({}))) as Record<string, unknown>;
    if (res.ok) return { kind: 'ok', summary: body as unknown as CheckoutSummaryData };
    if (res.status === 409)
      return {
        kind: 'changed',
        summary: body.quote as CheckoutSummaryData,
        changes: (body.changes as CheckoutChangeData[]) ?? [],
        message: String(body.message ?? 'Something changed.'),
      };
    if (res.status === 503) return { kind: 'taxerror', message: String(body.message ?? '') };
    if (res.status === 422) return { kind: 'blocked', code: String(body.code ?? ''), message: String(body.message ?? 'We could not check out this cart.') };
    throw new Error('Could not validate checkout');
  },
};

type State =
  | { view: 'loading' }
  | { view: 'default'; summary: CheckoutSummaryData }
  | { view: 'changed'; summary: CheckoutSummaryData; changes: CheckoutChangeData[]; message: string }
  | { view: 'taxerror' }
  | { view: 'blocked'; message: string }
  | { view: 'error' }
  | { view: 'signedOut' };

const readPrevious = () => sessionStorage.getItem(STORAGE_KEY);

function Steps() {
  return (
    <ol className="steps" aria-label="Checkout steps">
      <li aria-current="step">Review</li>
      <li>Payment option</li>
      <li>Secure payment</li>
      <li>Confirmation</li>
    </ol>
  );
}

const day = (iso: string) => new Date(`${iso}T00:00:00`).toLocaleDateString('en-US', { month: 'short', day: 'numeric' });

/** SCR-021 Checkout review and validation (states: default, changed, taxerror, loading). AC-064..AC-068. */
export function Checkout({ api = defaultCheckoutApi }: { api?: CheckoutApi }) {
  const [state, setState] = useState<State>({ view: 'loading' });
  const [attempt, setAttempt] = useState(0);
  const [pointsToApply, setPointsToApply] = useState(0);
  const [accepted, setAccepted] = useState(false);
  const navigate = useNavigate();
  const first = useRef(true);

  const apply = useCallback((r: ValidateResult) => {
    if (r.kind === 'ok') {
      sessionStorage.setItem(STORAGE_KEY, r.summary.validationId);
      setState({ view: 'default', summary: r.summary });
    } else if (r.kind === 'changed') setState({ view: 'changed', summary: r.summary, changes: r.changes, message: r.message });
    else if (r.kind === 'taxerror') setState({ view: 'taxerror' });
    else setState({ view: 'blocked', message: r.message });
  }, []);

  useEffect(() => {
    let cancelled = false;
    if (!first.current) setState({ view: 'loading' });
    first.current = false;
    api.validate({ previousValidationId: readPrevious(), pointsToApply }).then(
      (r) => !cancelled && apply(r),
      (e: unknown) => !cancelled && setState(e instanceof UnauthorizedError ? { view: 'signedOut' } : { view: 'error' }),
    );
    return () => {
      cancelled = true;
    };
  }, [api, attempt, pointsToApply, apply]);

  const retry = () => setAttempt((n) => n + 1);

  if (state.view === 'signedOut') return <Navigate to="/signin" replace />;
  if (state.view === 'loading') return <LoadingState label="Checkout: loading state" text="Loading checkout validation..." />;

  if (state.view === 'taxerror')
    return (
      <section aria-label="Checkout: tax error state">
        <h1>Review your order</h1>
        <Steps />
        <div className="alert error" role="alert">
          <div>
            <strong>We cannot calculate sales tax right now.</strong> Checkout is paused. We never guess tax. Please try again in a moment. Your cart is saved.
          </div>
        </div>
        <button type="button" className="btn" onClick={retry}>Retry</button>{' '}
        <Link className="btn secondary" to="/cart">Back to cart</Link>
      </section>
    );

  if (state.view === 'blocked' || state.view === 'error')
    return (
      <section aria-label="Checkout: error state">
        <h1>Review your order</h1>
        <Steps />
        <div className="alert warn" role="alert">
          <div>
            <strong>Checkout is paused.</strong>{' '}
            {state.view === 'blocked' ? state.message : 'We could not validate your order. Try again.'}
          </div>
        </div>
        <button type="button" className="btn" onClick={retry}>Try again</button>{' '}
        <Link className="btn secondary" to="/cart">Back to cart</Link>
      </section>
    );

  const s = state.summary;
  const changed = state.view === 'changed';
  const needsAcceptance = s.schedule.required && !accepted;

  const acceptChanges = () => {
    sessionStorage.setItem(STORAGE_KEY, s.validationId);
    setState({ view: 'default', summary: s });
  };
  const goOn = () => {
    sessionStorage.setItem(STORAGE_KEY, s.validationId);
    navigate('/payment-options');
  };

  return (
    <section aria-label={changed ? 'Checkout: changed state' : 'Checkout: default state'}>
      <h1>Review your order</h1>
      <Steps />
      {state.view === 'changed' ? (
        <div className="alert warning" role="status">
          <div>
            <strong>Something changed.</strong> {state.message}
          </div>
        </div>
      ) : (
        <div className="alert success" role="status">
          <div>Availability, dates, prices, promotions and sales tax were checked just now.</div>
        </div>
      )}
      <div className="layout-2">
        <div className="stack">
          {state.view === 'changed' && (
            <div className="card">
              <h2>Changes</h2>
              <ul>
                {state.changes.map((c, i) => (
                  <li key={i}>{c.message}</li>
                ))}
              </ul>
            </div>
          )}
          <div className="card">
            <h2>Items</h2>
            <ul>
              {s.lines.map((l) => (
                <li key={l.lineId}>
                  {l.description}: {formatMoney(l.price.minor)}
                  {l.serviceDate ? ` (${day(l.serviceDate)})` : ''}
                  <ul className="small muted" aria-label={`Charges for ${l.packageName}`}>
                    {l.items.map((i, n) => (
                      <li key={n}>
                        {i.label}
                        {i.qty !== null && i.kind !== 'INTERIOR' ? ` x${i.qty}` : ''}: {formatMoney(i.amount.minor)}
                      </li>
                    ))}
                  </ul>
                </li>
              ))}
            </ul>
          </div>
          <div className="card">
            <h2>Points</h2>
            <p>
              Balance {s.points.balance.toLocaleString('en-US')} pts.{' '}
              {s.points.balance >= POINTS_STEP && (
                <label className="check" htmlFor="use-pts">
                  <input
                    type="checkbox"
                    id="use-pts"
                    name="use-pts"
                    checked={pointsToApply > 0}
                    onChange={(e) => setPointsToApply(e.target.checked ? POINTS_STEP : 0)}
                  />
                  <span>Apply {POINTS_STEP} points (-{formatMoney(POINTS_STEP * 5)})</span>
                </label>
              )}
            </p>
          </div>
          {s.schedule.required && (
            <div className="card" role="group" aria-label="Payment schedule and renewal terms">
              <h2>Payment schedule</h2>
              <p className="muted">Your plan spans several seasons or years, so it is paid in installments.</p>
              <ol>
                {s.schedule.installments.map((i) => (
                  <li key={i.label}>
                    {i.label}: {formatMoney(i.amount.minor)}
                  </li>
                ))}
              </ol>
              <h3>Renewal terms</h3>
              <p>{s.schedule.renewalTerms}</p>
              <label className="check" htmlFor="accept-schedule">
                <input type="checkbox" id="accept-schedule" name="accept-schedule" checked={accepted} onChange={(e) => setAccepted(e.target.checked)} />
                <span>I accept the payment schedule and renewal terms</span>
              </label>
            </div>
          )}
        </div>
        <aside className="card accent" aria-label="Order summary">
          <h2>Order summary</h2>
          <div className="summary">
            <div className="line">
              <span>Subtotal ({s.lines.length} {s.lines.length === 1 ? 'line' : 'lines'})</span>
              <span>{formatMoney(s.subtotal.minor)}</span>
            </div>
            {s.discounts.map((d) => (
              <div className="line discount" key={d.ruleId}>
                <span>
                  {d.name}
                  {d.capApplied ? ' (cap applied)' : ''}
                </span>
                <span>-{formatMoney(d.savings.minor)}</span>
              </div>
            ))}
            {s.capApplied && (
              <p className="small muted">Discount cap applied: discounts are limited to {s.capPct}% of the subtotal.</p>
            )}
            <div className="line">
              <span>Points applied</span>
              <span>{s.points.applied > 0 ? `-${formatMoney(s.points.value.minor)}` : formatMoney(0)}</span>
            </div>
            <div className="line">
              <span>Fees</span>
              <span>{formatMoney(s.fees.minor)}</span>
            </div>
            <div className="line">
              <span>{s.tax.label}</span>
              <span>{formatMoney(s.tax.amount.minor)}</span>
            </div>
            <div className="line total">
              <span>Total due (USD)</span>
              <span>{formatMoney(s.totalDue.minor)}</span>
            </div>
          </div>
          {changed ? (
            <button type="button" className="btn" style={{ width: '100%', marginTop: '.75rem' }} onClick={acceptChanges}>Accept and continue</button>
          ) : (
            <>
              <button type="button" className="btn" style={{ width: '100%', marginTop: '.75rem' }} disabled={needsAcceptance} aria-describedby={needsAcceptance ? 'accept-needed' : undefined} onClick={goOn}>
                Continue to payment option
              </button>
              {needsAcceptance && <p id="accept-needed" className="small muted">Accept the payment schedule and renewal terms to continue.</p>}
            </>
          )}
        </aside>
      </div>
    </section>
  );
}
