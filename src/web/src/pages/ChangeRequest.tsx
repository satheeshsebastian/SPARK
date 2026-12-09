import { useEffect, useRef, useState, type FormEvent } from 'react';
import { Link, Navigate, useParams } from 'react-router-dom';
import { defaultOrdersApi, type ChangeRequestData, type OrdersApi } from './Orders';
import { LoadingState, UnauthorizedError } from './Profile';

type Kind = 'change' | 'cancel-part' | 'cancel-all';

const KINDS: { value: Kind; label: string; type: 'CHANGE' | 'CANCEL'; prefix: string }[] = [
  { value: 'change', label: 'Change date or details', type: 'CHANGE', prefix: '' },
  { value: 'cancel-part', label: 'Cancel part of the order', type: 'CANCEL', prefix: 'Cancel part of the order: ' },
  { value: 'cancel-all', label: 'Cancel the whole order', type: 'CANCEL', prefix: 'Cancel the whole order: ' },
];

type State =
  | { view: 'loading' }
  | { view: 'default'; orderNumber: string }
  | { view: 'submitted'; request: ChangeRequestData }
  | { view: 'failed' }
  | { view: 'signedOut' };

/** SCR-029 Request change or cancellation (states: default, submitted, error). AC-079: the order stays as it is, staff review the request. */
export function ChangeRequest({ api = defaultOrdersApi }: { api?: OrdersApi }) {
  const { id = '' } = useParams();
  const [state, setState] = useState<State>({ view: 'loading' });
  const [kind, setKind] = useState<Kind>('change');
  const [note, setNote] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const resultRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    let cancelled = false;
    api.get(id).then(
      (o) => !cancelled && setState({ view: 'default', orderNumber: o.summary.orderNumber }),
      (e: unknown) => !cancelled && setState(e instanceof UnauthorizedError ? { view: 'signedOut' } : { view: 'failed' }),
    );
    return () => {
      cancelled = true;
    };
  }, [api, id]);

  useEffect(() => {
    if (state.view === 'submitted') resultRef.current?.focus();
  }, [state.view]);

  async function onSubmit(e: FormEvent) {
    e.preventDefault();
    if (busy) return;
    if (!note.trim()) {
      setError('Please add a short note so staff know what to change.');
      return;
    }
    const chosen = KINDS.find((k) => k.value === kind)!;
    setBusy(true);
    setError(null);
    try {
      const r = await api.submit(id, chosen.type, `${chosen.prefix}${note.trim()}`);
      if (r.status === 'ok') setState({ view: 'submitted', request: r.request });
      else setError(r.message);
    } catch (err) {
      if (err instanceof UnauthorizedError) setState({ view: 'signedOut' });
      else setError('We could not send your request. Try again.');
    } finally {
      setBusy(false);
    }
  }

  if (state.view === 'signedOut') return <Navigate to="/signin" replace />;
  if (state.view === 'loading') return <LoadingState label="Request a change or cancellation: loading state" text="Loading order..." />;
  if (state.view === 'failed')
    return (
      <section aria-label="Request a change or cancellation: error state">
        <h1>Request a change</h1>
        <div className="alert error" role="alert">We could not load this order. <Link to="/orders">Back to orders</Link></div>
      </section>
    );
  if (state.view === 'submitted') {
    const r = state.request;
    return (
      <section aria-label="Request a change or cancellation: submitted state">
        <h1>Request received</h1>
        <div ref={resultRef} tabIndex={-1}>
          <div className="alert success" role="status">
            Request <strong>{r.number}</strong> is <strong>Open</strong>. Nothing on your order changed yet.{' '}
            {r.locationName ? `Staff at the ${r.locationName} location` : 'Our staff'} will review it and email you the outcome.
          </div>
        </div>
        <Link className="btn" to="/orders">Back to orders</Link>
      </section>
    );
  }

  return (
    <section aria-label="Request a change or cancellation: default state">
      <h1>Request a change</h1>
      <div className="card" style={{ maxWidth: 680 }}>
        <p>
          Order <strong>{state.orderNumber}</strong>. Your order stays as it is until our staff review your request.
        </p>
        <form onSubmit={onSubmit} noValidate>
          <fieldset>
            <legend>What do you need?</legend>
            {KINDS.map((k) => (
              <label key={k.value} className="check">
                <input type="radio" name="crt" value={k.value} checked={kind === k.value} onChange={() => setKind(k.value)} /> {k.label}
              </label>
            ))}
          </fieldset>
          <div className="field">
            <label htmlFor="cr-note">Tell us more</label>
            <textarea id="cr-note" value={note} onChange={(e) => setNote(e.target.value)} aria-invalid={error ? true : undefined} aria-describedby={error ? 'cr-err' : undefined} />
          </div>
          {error && (
            <div id="cr-err" className="alert error" role="alert">{error}</div>
          )}
          <button className="btn" type="submit" disabled={busy}>Submit request</button>
        </form>
      </div>
    </section>
  );
}
