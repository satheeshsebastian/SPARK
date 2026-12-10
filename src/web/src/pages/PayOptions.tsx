import { useEffect, useState } from 'react';
import { Link, Navigate, useNavigate } from 'react-router-dom';
import { formatMoney } from './Packages';
import { LoadingState, UnauthorizedError, authHeaders } from './Profile';

export interface Money {
  amount: number;
  minor: number;
  currency: string;
}

export interface ScheduleLine {
  sequence: number;
  label: string;
  season: string;
  year: number;
  amount: Money;
  dueDate: string;
}

export interface PayOption {
  mode: 'FULL' | 'INSTALLMENTS';
  dueNow: Money;
  schedule: ScheduleLine[];
}

export interface PaymentOptions {
  validationId: string;
  total: Money;
  installmentsEligible: boolean;
  full: PayOption;
  installments: PayOption | null;
  renewalTerms: string;
  termsVersion: string;
}

export interface StartPayment {
  validationId: string;
  payMode: 'FULL' | 'INSTALLMENTS';
  autoRenewOptIn: boolean;
}

export interface PayOptionsApi {
  load: (validationId: string) => Promise<PaymentOptions>;
  start: (body: StartPayment) => Promise<string>;
}

export const VALIDATION_KEY = 'spark.checkoutValidationId';

export const defaultPayOptionsApi: PayOptionsApi = {
  async load(validationId) {
    const res = await fetch(`/api/v1/checkout/payment-options?validationId=${encodeURIComponent(validationId)}`, { headers: authHeaders() });
    if (res.status === 401) throw new UnauthorizedError();
    if (!res.ok) throw new Error('Could not load payment options');
    return (await res.json()) as PaymentOptions;
  },
  async start(body) {
    const res = await fetch('/api/v1/checkout/sessions', {
      method: 'POST',
      headers: authHeaders({ 'Content-Type': 'application/json' }),
      body: JSON.stringify(body),
    });
    if (res.status === 401) throw new UnauthorizedError();
    if (!res.ok) throw new Error('Could not start payment');
    return ((await res.json()) as { hostedUrl: string }).hostedUrl;
  },
};

/** Formats an ISO date (YYYY-MM-DD) as written in the schedule, e.g. "Mar 1, 2027". */
export function formatDue(iso: string): string {
  const [y, m, d] = iso.split('-').map(Number);
  return new Date(Date.UTC(y, m - 1, d)).toLocaleDateString('en-US', { month: 'short', day: 'numeric', year: 'numeric', timeZone: 'UTC' });
}

type State = { view: 'loading' } | { view: 'ready'; options: PaymentOptions } | { view: 'error' } | { view: 'signedOut' };

const TERMS_ERROR = 'Accept the payment schedule and renewal terms to continue.';

/**
 * SCR-022 Pay in full or installments (states: default, error, loading). AC-109: both options with the complete schedule and the amount due now;
 * AC-111: auto-renew is an unticked opt-in box. The card is entered on the provider's hosted page, never here.
 */
export function PayOptions({ api = defaultPayOptionsApi }: { api?: PayOptionsApi }) {
  const validationId = sessionStorage.getItem(VALIDATION_KEY);
  const [state, setState] = useState<State>({ view: 'loading' });
  const [mode, setMode] = useState<'FULL' | 'INSTALLMENTS'>('FULL');
  const [autoRenew, setAutoRenew] = useState(false);
  const [accepted, setAccepted] = useState(false);
  const [problem, setProblem] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const navigate = useNavigate();

  useEffect(() => {
    if (!validationId) return;
    let cancelled = false;
    api.load(validationId).then(
      (options) => !cancelled && setState({ view: 'ready', options }),
      (e: unknown) => !cancelled && setState(e instanceof UnauthorizedError ? { view: 'signedOut' } : { view: 'error' }),
    );
    return () => {
      cancelled = true;
    };
  }, [api, validationId]);

  if (!validationId) return <Navigate to="/cart" replace />;
  if (state.view === 'signedOut') return <Navigate to="/signin" replace />;

  const submit = async () => {
    if (state.view !== 'ready') return;
    if (mode === 'INSTALLMENTS' && !accepted) {
      setProblem(TERMS_ERROR);
      return;
    }
    setProblem(null);
    setBusy(true);
    try {
      const url = await api.start({ validationId, payMode: mode, autoRenewOptIn: mode === 'INSTALLMENTS' && autoRenew });
      navigate(url);
    } catch (e) {
      setBusy(false);
      if (e instanceof UnauthorizedError) setState({ view: 'signedOut' });
      else setProblem('We could not start your payment. Try again.');
    }
  };

  return (
    <main>
      <h1>Choose how to pay</h1>
      <ol className="steps" aria-label="Checkout steps">
        <li>Review</li>
        <li aria-current="step">Payment option</li>
        <li>Secure payment</li>
        <li>Confirmation</li>
      </ol>
      {state.view === 'loading' && <LoadingState label="Payment options: loading state" text="Loading payment options..." />}
      {state.view === 'error' && (
        <section aria-label="Payment options: error state">
          <div className="alert alert-error" role="alert">
            We could not load your payment options. <Link to="/checkout">Back to checkout</Link>
          </div>
        </section>
      )}
      {state.view === 'ready' && (
        <Options
          options={state.options}
          mode={mode}
          setMode={(m) => {
            setMode(m);
            setProblem(null);
          }}
          autoRenew={autoRenew}
          setAutoRenew={setAutoRenew}
          accepted={accepted}
          setAccepted={setAccepted}
          problem={problem}
          busy={busy}
          onContinue={() => void submit()}
        />
      )}
    </main>
  );
}

interface OptionsProps {
  options: PaymentOptions;
  mode: 'FULL' | 'INSTALLMENTS';
  setMode: (m: 'FULL' | 'INSTALLMENTS') => void;
  autoRenew: boolean;
  setAutoRenew: (v: boolean) => void;
  accepted: boolean;
  setAccepted: (v: boolean) => void;
  problem: string | null;
  busy: boolean;
  onContinue: () => void;
}

function Options({ options, mode, setMode, autoRenew, setAutoRenew, accepted, setAccepted, problem, busy, onContinue }: OptionsProps) {
  const inst = options.installmentsEligible ? options.installments : null;
  const chosen = mode === 'INSTALLMENTS' && inst ? inst : options.full;
  const more = inst ? inst.schedule.length - 1 : 0;

  return (
    <section aria-label={`Payment options: ${problem ? 'error' : 'default'} state`}>
      {problem && (
        <div className="alert alert-error" role="alert">
          {problem}
        </div>
      )}
      <div className="grid-2">
        <div>
          <fieldset className="card">
            <legend>Payment option</legend>
            <label className="row">
              <input type="radio" name="payMode" value="FULL" checked={mode === 'FULL'} onChange={() => setMode('FULL')} />
              <span>Pay in full - {formatMoney(options.full.dueNow.minor)} today</span>
            </label>
            {mode === 'FULL' && <p className="muted small">One payment of {formatMoney(options.full.dueNow.minor)} now. No renewal.</p>}
            {inst ? (
              <label className="row">
                <input type="radio" name="payMode" value="INSTALLMENTS" checked={mode === 'INSTALLMENTS'} onChange={() => setMode('INSTALLMENTS')} />
                <span>
                  Installments - {formatMoney(inst.dueNow.minor)} today, then {more} more before each season
                </span>
              </label>
            ) : (
              <p className="muted small">Installments are available when your order covers more than one season or year.</p>
            )}
          </fieldset>

          {mode === 'INSTALLMENTS' && inst && (
            <>
              <div className="table-wrap" role="region" aria-label="Installment schedule" tabIndex={0}>
                <table>
                  <caption>Installment schedule</caption>
                  <thead>
                    <tr>
                      <th scope="col">#</th>
                      <th scope="col">Due</th>
                      <th scope="col">Covers</th>
                      <th scope="col">Amount</th>
                    </tr>
                  </thead>
                  <tbody>
                    {inst.schedule.map((s) => (
                      <tr key={s.sequence}>
                        <td>{s.sequence}</td>
                        <td>{s.sequence === 1 ? 'Today' : formatDue(s.dueDate)}</td>
                        <td>{s.label}</td>
                        <td>{formatMoney(s.amount.minor)}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              <p className="muted small">
                Total of installments: {formatMoney(inst.schedule.reduce((sum, s) => sum + s.amount.minor, 0))} (tax included). The first installment confirms your order.
              </p>
              <div className="card flat">
                <label className="row">
                  <input type="checkbox" checked={autoRenew} onChange={(e) => setAutoRenew(e.target.checked)} />
                  <span>
                    Opt in to auto-renew. Renew these seasons each year at then-current prices; we email you 30 days before every charge and you can cancel any time before the next
                    charge. (Not selected by default.)
                  </span>
                </label>
              </div>
              <div className="card">
                <h2>Renewal and payment terms</h2>
                <p className="small">{options.renewalTerms}</p>
                <p className="muted small">Terms version {options.termsVersion}</p>
                <label className="row">
                  <input type="checkbox" checked={accepted} onChange={(e) => setAccepted(e.target.checked)} aria-invalid={problem ? true : undefined} />
                  <span>I accept the payment schedule and renewal terms.</span>
                </label>
              </div>
            </>
          )}
        </div>
        <aside className="card" aria-label="Due today">
          <h2>Due today</h2>
          <p className="big-price">{formatMoney(chosen.dueNow.minor)}</p>
          <button type="button" className="btn btn-primary" disabled={busy} onClick={onContinue}>
            Continue to secure payment
          </button>
          <p>
            <Link to="/checkout">Back</Link>
          </p>
        </aside>
      </div>
    </section>
  );
}
