import { useEffect, useState } from 'react';
import { Link, Navigate, useSearchParams } from 'react-router-dom';
import { defaultPaymentApi, type PaymentApi, type PaymentSessionData } from './HostedPayment';
import { LoadingState, UnauthorizedError } from './Profile';

type State =
  | { view: 'loading' }
  | { view: 'failed' }
  | { view: 'abandoned' }
  | { view: 'error' }
  | { view: 'signedOut' }
  | { view: 'confirmed' };

/** SCR-025 Payment failed or cancelled (states: failed, abandoned). AC-073: no order, no charge, held dates released, cart kept. */
export function PaymentFailed({ api = defaultPaymentApi }: { api?: PaymentApi }) {
  const [params] = useSearchParams();
  const id = params.get('session');
  const [state, setState] = useState<State>({ view: 'loading' });

  useEffect(() => {
    if (!id) return;
    let cancelled = false;
    api.get(id).then(
      (s: PaymentSessionData) => {
        if (cancelled) return;
        setState({ view: s.status === 'CONFIRMED' ? 'confirmed' : s.status === 'ABANDONED' ? 'abandoned' : 'failed' });
      },
      (e: unknown) => !cancelled && setState(e instanceof UnauthorizedError ? { view: 'signedOut' } : { view: 'error' }),
    );
    return () => {
      cancelled = true;
    };
  }, [api, id]);

  if (!id) return <Navigate to="/cart" replace />;
  if (state.view === 'signedOut') return <Navigate to="/signin" replace />;
  if (state.view === 'confirmed') return <Navigate to={`/order/confirmation?session=${id}`} replace />;

  return (
    <main>
      {state.view === 'loading' && (
        <section aria-label="Payment result: loading state">
          <LoadingState label="Loading" text="Checking your payment..." />
        </section>
      )}
      {state.view === 'error' && (
        <section aria-label="Payment result: error state">
          <div className="alert alert-error" role="alert">
            Something went wrong. We could not load the payment result. <Link to="/cart">Back to cart</Link>
          </div>
        </section>
      )}
      {state.view === 'failed' && (
        <section aria-label="Payment result: failed state">
          <h1>Payment did not go through</h1>
          <div className="alert alert-error" role="alert">
            The provider declined the payment. No order was placed and you were not charged. Held dates were released.
          </div>
          <p>
            <Link to="/payment-options">Try payment again</Link> <Link to="/cart">Back to cart</Link> <Link to="/contact">Ask for help</Link>
          </p>
        </section>
      )}
      {state.view === 'abandoned' && (
        <section aria-label="Payment result: abandoned state">
          <h1>Checkout cancelled</h1>
          <div className="alert alert-info" role="status">
            You left the payment page. No order was placed. Your cart is saved and dates were released.
          </div>
          <p>
            <Link to="/cart">Return to cart</Link>
          </p>
        </section>
      )}
    </main>
  );
}
