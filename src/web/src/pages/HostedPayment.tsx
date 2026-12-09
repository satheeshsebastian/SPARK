import { useEffect, useState } from 'react';
import { Link, Navigate, useNavigate, useSearchParams } from 'react-router-dom';
import { formatMoney } from './Packages';
import { LoadingState, UnauthorizedError, authHeaders } from './Profile';

export interface PaymentSessionData {
  id: string;
  status: 'PENDING' | 'CONFIRMED' | 'FAILED' | 'ABANDONED';
  payMode: 'FULL' | 'INSTALLMENTS';
  installmentCount: number;
  amountDueNowMinor: number;
  totalMinor: number;
  orderNumber: string | null;
  customerName: string;
  email: string;
  bookingSummary: { description: string; serviceDate: string | null; text: string }[];
  holdReleased: boolean;
  receiptSent: boolean;
  failureReason: string | null;
  autoRenewOptIn: boolean;
  cadence: string | null;
  next: { label: string; amountMinor: number } | null;
}

export type SimulateOutcome = 'succeeded' | 'failed' | 'cancelled';

export interface PaymentApi {
  get: (id: string) => Promise<PaymentSessionData>;
  simulate: (id: string, outcome: SimulateOutcome) => Promise<void>;
}

export const defaultPaymentApi: PaymentApi = {
  async get(id) {
    const res = await fetch(`/api/v1/checkout/sessions/${encodeURIComponent(id)}`, { headers: authHeaders() });
    if (res.status === 401) throw new UnauthorizedError();
    if (!res.ok) throw new Error('Could not load payment session');
    const body = (await res.json()) as { session?: PaymentSessionData } & PaymentSessionData;
    return body.session ?? body;
  },
  async simulate(id, outcome) {
    const res = await fetch(`/api/v1/checkout/sessions/${encodeURIComponent(id)}/simulate`, {
      method: 'POST',
      headers: authHeaders({ 'Content-Type': 'application/json' }),
      body: JSON.stringify({ outcome }),
    });
    if (res.status === 401) throw new UnauthorizedError();
    if (!res.ok) throw new Error('Could not complete payment');
  },
};

type State = { view: 'loading' } | { view: 'default'; session: PaymentSessionData } | { view: 'error' } | { view: 'signedOut' };

/** SCR-023 Hosted payment (simulated provider page; states: default, loading). AC-069, AC-071. No card inputs exist here. */
export function HostedPayment({ api = defaultPaymentApi }: { api?: PaymentApi }) {
  const [params] = useSearchParams();
  const id = params.get('session');
  const [state, setState] = useState<State>({ view: 'loading' });
  const [busy, setBusy] = useState(false);
  const navigate = useNavigate();

  useEffect(() => {
    if (!id) return;
    let cancelled = false;
    api.get(id).then(
      (session) => !cancelled && setState({ view: 'default', session }),
      (e: unknown) => !cancelled && setState(e instanceof UnauthorizedError ? { view: 'signedOut' } : { view: 'error' }),
    );
    return () => {
      cancelled = true;
    };
  }, [api, id]);

  if (!id) return <Navigate to="/cart" replace />;
  if (state.view === 'signedOut') return <Navigate to="/signin" replace />;

  const act = async (outcome: SimulateOutcome) => {
    setBusy(true);
    try {
      await api.simulate(id, outcome);
      navigate(outcome === 'succeeded' ? `/order/confirmation?session=${id}` : `/pay/failed?session=${id}`);
    } catch (e) {
      setBusy(false);
      setState(e instanceof UnauthorizedError ? { view: 'signedOut' } : { view: 'error' });
    }
  };

  return (
    <main>
      <h1>Secure payment</h1>
      <ol className="steps" aria-label="Checkout steps">
        <li>Review</li>
        <li>Payment option</li>
        <li aria-current="step">Secure payment</li>
        <li>Confirmation</li>
      </ol>
      {state.view === 'loading' && (
        <section aria-label="Hosted payment: loading state">
          <LoadingState label="Redirecting" text="Redirecting you to the payment provider..." />
        </section>
      )}
      {state.view === 'error' && (
        <section aria-label="Hosted payment: error state">
          <div className="alert alert-error" role="alert">
            Something went wrong. We could not open the payment page. <Link to="/cart">Back to cart</Link>
          </div>
        </section>
      )}
      {state.view === 'default' && (
        <section aria-label="Hosted payment: default state">
          <div className="alert alert-info" role="status">
            You are now on the payment provider&apos;s hosted page. SPARK never sees or stores your card number or security code.
          </div>
          <div className="card">
            <h2>Card details</h2>
            <p>Entered on the provider&apos;s page. No card inputs exist in the SPARK app.</p>
            <p>Merchant: SPARK Seasonal Decorating</p>
            <p>
              Amount: {formatMoney(state.session.amountDueNowMinor)}
              {state.session.payMode === 'INSTALLMENTS' ? ` (installment 1 of ${state.session.installmentCount})` : ''}
            </p>
            <button type="button" className="btn btn-primary" disabled={busy} onClick={() => void act('succeeded')}>
              Pay {formatMoney(state.session.amountDueNowMinor)} (simulate success)
            </button>{' '}
            <button type="button" className="btn" disabled={busy} onClick={() => void act('failed')}>
              Simulate decline
            </button>{' '}
            <button type="button" className="btn" disabled={busy} onClick={() => void act('cancelled')}>
              Cancel and return
            </button>
          </div>
        </section>
      )}
    </main>
  );
}
