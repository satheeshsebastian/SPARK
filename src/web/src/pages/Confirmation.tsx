import { useCallback, useEffect, useState } from 'react';
import { Link, Navigate, useSearchParams } from 'react-router-dom';
import { defaultPaymentApi, type PaymentApi, type PaymentSessionData } from './HostedPayment';
import { formatMoney } from './Packages';
import { LoadingState, UnauthorizedError } from './Profile';

type State =
  | { view: 'loading' }
  | { view: 'pending' }
  | { view: 'default'; session: PaymentSessionData }
  | { view: 'error' }
  | { view: 'signedOut' }
  | { view: 'notConfirmed'; status: string };

const usd = (minor: number) => formatMoney(minor);

/** SCR-024 Order confirmation (states: default, pending, error). AC-070, AC-072, AC-074. Shows the immutable snapshot-based summary. */
export function Confirmation({ api = defaultPaymentApi, pollMs = 2000 }: { api?: PaymentApi; pollMs?: number }) {
  const [params] = useSearchParams();
  const id = params.get('session');
  const [state, setState] = useState<State>({ view: 'loading' });
  const [attempt, setAttempt] = useState(0);

  const retry = useCallback(() => {
    setState({ view: 'loading' });
    setAttempt((n) => n + 1);
  }, []);

  useEffect(() => {
    if (!id) return;
    let cancelled = false;
    let timer: ReturnType<typeof setTimeout> | undefined;
    const load = () =>
      api.get(id).then(
        (session) => {
          if (cancelled) return;
          if (session.status === 'CONFIRMED') setState({ view: 'default', session });
          else if (session.status === 'PENDING') {
            setState({ view: 'pending' });
            timer = setTimeout(() => void load(), pollMs);
          } else setState({ view: 'notConfirmed', status: session.status });
        },
        (e: unknown) => !cancelled && setState(e instanceof UnauthorizedError ? { view: 'signedOut' } : { view: 'error' }),
      );
    void load();
    return () => {
      cancelled = true;
      if (timer) clearTimeout(timer);
    };
  }, [api, id, pollMs, attempt]);

  if (!id) return <Navigate to="/cart" replace />;
  if (state.view === 'signedOut') return <Navigate to="/signin" replace />;
  if (state.view === 'notConfirmed') return <Navigate to={`/pay/failed?session=${id}`} replace />;

  return (
    <main>
      {state.view === 'loading' && (
        <section aria-label="Confirmation: loading state">
          <h1>Confirming your payment</h1>
          <LoadingState label="Loading confirmation" text="Loading your confirmation..." />
        </section>
      )}
      {state.view === 'pending' && (
        <section aria-label="Confirmation: pending state">
          <h1>Confirming your payment</h1>
          <div className="alert alert-info" role="status">
            We are waiting for the payment provider to confirm. Your order is not final until payment is confirmed. You do not need to pay again.
          </div>
        </section>
      )}
      {state.view === 'error' && (
        <section aria-label="Confirmation: error state">
          <div className="alert alert-error" role="alert">
            Something went wrong. We could not load your confirmation. Check your email for the receipt.
          </div>
          <button type="button" className="btn" onClick={retry}>
            Try again
          </button>
        </section>
      )}
      {state.view === 'default' && (
        <section aria-label="Confirmation: default state">
          <h1>Thank you, {state.session.customerName.split(' ')[0]}!</h1>
          <div className="alert alert-success" role="status">
            Payment confirmed. Order <b>{state.session.orderNumber}</b> is <b>Confirmed</b>. A receipt and booking summary were emailed to{' '}
            {state.session.email}.
          </div>
          <div className="card">
            <h2>Booking summary</h2>
            <ul>
              {state.session.bookingSummary.map((l, i) => (
                <li key={i}>{l.text}</li>
              ))}
            </ul>
          </div>
          <div className="card">
            <h2>Payment</h2>
            <dl>
              <dt>Option</dt>
              <dd>{state.session.payMode === 'INSTALLMENTS' ? `Installments (${state.session.installmentCount})` : 'Pay in full'}</dd>
              <dt>Paid today</dt>
              <dd>{usd(state.session.amountDueNowMinor)}</dd>
              <dt>Next charge</dt>
              <dd>{state.session.next ? `${state.session.next.label}: ${usd(state.session.next.amountMinor)}` : 'None'}</dd>
              <dt>Auto-renew</dt>
              <dd>{state.session.autoRenewOptIn ? 'On' : 'Off'}</dd>
            </dl>
          </div>
          <p>
            <Link to="/orders">View my orders</Link>
            {state.session.payMode === 'INSTALLMENTS' && (
              <>
                {' '}
                <Link to="/orders">Manage installments</Link>
              </>
            )}
          </p>
        </section>
      )}
    </main>
  );
}
