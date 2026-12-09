import { useEffect, useState, type FormEvent } from 'react';
import { Link, Navigate, useSearchParams } from 'react-router-dom';
import { formatMoney } from './Packages';
import type { Money } from './PlanTiers';
import { LoadingState, UnauthorizedError, authHeaders } from './Profile';

/** What the purchaser must see and accept before any payment (`GET /me/gifts/terms`, AC-063). */
export interface GiftTerms {
  version: number;
  nonRefundable: string;
  terms: string;
  restrictions: string[];
  serviceAreas: { name: string; postalCodes: string[] }[];
  earliestSendDate: string;
  latestSendDate: string;
}

/** The package selection carried over from the configurator in the page address. */
export interface GiftSelection {
  packageId: string;
  scope: string;
  tierId: string | null;
  rooms: number | null;
  roomTypes: string[];
  areas: string[];
  addOns: { addOnId: string; qty: number }[];
}

export interface GiftRequest extends GiftSelection {
  recipientName: string;
  recipientEmail: string;
  message: string;
  sendDate: string;
  termsAccepted: boolean;
}

export interface GiftCreated {
  id: string;
  packageName: string;
  recipientEmail: string;
  sendDate: string;
  price: Money;
}

/** Field errors reported by the server (400 VALIDATION_FAILED). */
export class GiftFieldErrors extends Error {
  constructor(public readonly errors: Record<string, string>) {
    super('Check the highlighted fields.');
  }
}

export interface GiftApi {
  terms: () => Promise<GiftTerms>;
  create: (request: GiftRequest) => Promise<GiftCreated>;
}

export const defaultGiftApi: GiftApi = {
  async terms() {
    const res = await fetch('/api/v1/me/gifts/terms', { headers: authHeaders() });
    if (res.status === 401) throw new UnauthorizedError();
    if (!res.ok) throw new Error('Could not load the gift terms');
    return (await res.json()) as GiftTerms;
  },
  async create(request) {
    const res = await fetch('/api/v1/gifts', {
      method: 'POST',
      headers: authHeaders({ 'Content-Type': 'application/json' }),
      body: JSON.stringify(request),
    });
    if (res.status === 401) throw new UnauthorizedError();
    const body = (await res.json().catch(() => ({}))) as { errors?: Record<string, string>; message?: string };
    if (res.status === 400 && body.errors) throw new GiftFieldErrors(body.errors);
    if (!res.ok) throw new Error(body.message ?? 'Could not add the gift');
    return body as unknown as GiftCreated;
  },
};

/** Reads the chosen package, part, tier and room count from the address (`?packageId=..&scope=..&tierId=..&rooms=..`). */
export function selectionFrom(params: URLSearchParams): GiftSelection | null {
  const packageId = params.get('packageId');
  const scope = (params.get('scope') ?? 'BOTH').toUpperCase();
  if (!packageId || !['INTERIOR', 'EXTERIOR', 'BOTH'].includes(scope)) return null;
  const list = (k: string) => (params.get(k) ?? '').split(',').filter(Boolean);
  const rooms = params.get('rooms');
  return {
    packageId,
    scope,
    tierId: params.get('tierId'),
    rooms: rooms !== null && rooms !== '' && !Number.isNaN(Number(rooms)) ? Number(rooms) : null,
    roomTypes: list('roomTypes'),
    areas: list('areas'),
    addOns: list('addOns').flatMap((p) => {
      const [addOnId, qty] = p.split(':');
      return addOnId && Number(qty) > 0 ? [{ addOnId, qty: Number(qty) }] : [];
    }),
  };
}

type State =
  | { view: 'loading' }
  | { view: 'ready'; terms: GiftTerms }
  | { view: 'failed'; message: string }
  | { view: 'signedOut' };

const SCOPE_TEXT: Record<string, string> = { INTERIOR: 'interior only', EXTERIOR: 'exterior only', BOTH: 'interior and exterior' };

/** SCR-020 Gift a package (states: default, error). AC-062, AC-063: restrictions and terms are shown and accepted before the gift is added. */
export function GiftPurchase({ api = defaultGiftApi }: { api?: GiftApi }) {
  const [params] = useSearchParams();
  const selection = selectionFrom(params);
  const [state, setState] = useState<State>({ view: 'loading' });
  const [attempt, setAttempt] = useState(0);
  const [name, setName] = useState('');
  const [email, setEmail] = useState('');
  const [message, setMessage] = useState('');
  const [sendDate, setSendDate] = useState('');
  const [accepted, setAccepted] = useState(false);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [failure, setFailure] = useState('');
  const [busy, setBusy] = useState(false);
  const [added, setAdded] = useState<GiftCreated | null>(null);

  useEffect(() => {
    let cancelled = false;
    api.terms().then(
      (terms) => {
        if (cancelled) return;
        setState({ view: 'ready', terms });
        setSendDate((d) => d || terms.earliestSendDate);
      },
      (e: unknown) => !cancelled && setState(e instanceof UnauthorizedError ? { view: 'signedOut' } : { view: 'failed', message: 'We could not load the gift terms. Try again.' }),
    );
    return () => {
      cancelled = true;
    };
  }, [api, attempt]);

  if (state.view === 'signedOut') return <Navigate to="/signin" replace />;
  if (state.view === 'loading') return <LoadingState label="Gift a package: loading state" text="Loading the gift terms..." />;
  if (state.view === 'failed')
    return (
      <section aria-label="Gift a package: error state">
        <h1>Gift a package</h1>
        <div className="alert error" role="alert">
          <div><strong>Something went wrong.</strong> {state.message}</div>
        </div>
        <button type="button" className="btn" onClick={() => { setState({ view: 'loading' }); setAttempt((n) => n + 1); }}>Try again</button>
      </section>
    );

  const terms = state.terms;

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    if (!selection || busy) return;
    const local: Record<string, string> = {};
    if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email.trim())) local.recipientEmail = 'Enter a valid recipient email address.';
    if (!sendDate) local.sendDate = 'Choose the date the gift is sent.';
    if (!accepted) local.termsAccepted = 'Accept the gift terms to continue.';
    setErrors(local);
    setFailure('');
    if (Object.keys(local).length > 0) return;
    setBusy(true);
    try {
      setAdded(await api.create({ ...selection, recipientName: name.trim(), recipientEmail: email.trim(), message: message.trim(), sendDate, termsAccepted: accepted }));
    } catch (err) {
      if (err instanceof UnauthorizedError) setState({ view: 'signedOut' });
      else if (err instanceof GiftFieldErrors) setErrors(err.errors);
      else setFailure(err instanceof Error ? err.message : 'We could not add the gift. Try again.');
    } finally {
      setBusy(false);
    }
  };

  const problems = Object.entries(errors);
  const fieldError = (k: string) => errors[k];

  return (
    <section aria-label="Gift a package: default state">
      <h1>Gift a package</h1>
      {(problems.length > 0 || failure) && (
        <div className="alert error" role="alert">
          <div>
            <strong>Something went wrong.</strong> {failure || problems.map(([, v]) => v).join(' ')}
          </div>
        </div>
      )}
      <form className="layout-2" onSubmit={(e) => void submit(e)} noValidate>
        <div className="stack">
          <fieldset className="card">
            <legend>Package</legend>
            {selection ? (
              <p>
                Selected package: {SCOPE_TEXT[selection.scope]}
                {selection.rooms !== null ? `, ${selection.rooms} ${selection.rooms === 1 ? 'room' : 'rooms'}` : ''}.{' '}
                <Link to="/packages">Change</Link>
              </p>
            ) : (
              <p role="alert">Choose a package first. <Link to="/packages">Browse packages</Link></p>
            )}
          </fieldset>
          <fieldset className="card">
            <legend>Recipient</legend>
            <label htmlFor="g-name">Recipient name</label>
            <input id="g-name" value={name} maxLength={120} onChange={(e) => setName(e.target.value)} />
            <label htmlFor="g-mail">Recipient email</label>
            <input id="g-mail" type="email" required value={email} onChange={(e) => setEmail(e.target.value)}
              aria-invalid={fieldError('recipientEmail') ? true : undefined} aria-describedby={fieldError('recipientEmail') ? 'g-mail-err' : undefined} />
            {fieldError('recipientEmail') && <p id="g-mail-err" className="small">{fieldError('recipientEmail')}</p>}
            <label htmlFor="g-msg">Message</label>
            <textarea id="g-msg" rows={3} maxLength={500} value={message} onChange={(e) => setMessage(e.target.value)} />
            <label htmlFor="g-date">Send date</label>
            <input id="g-date" type="date" required value={sendDate} min={terms.earliestSendDate} max={terms.latestSendDate} onChange={(e) => setSendDate(e.target.value)}
              aria-invalid={fieldError('sendDate') ? true : undefined} aria-describedby={fieldError('sendDate') ? 'g-date-err' : undefined} />
            {fieldError('sendDate') && <p id="g-date-err" className="small">{fieldError('sendDate')}</p>}
          </fieldset>
          <fieldset className="card">
            <legend>Gift terms</legend>
            <div className="alert info" role="note">
              <div>
                <strong>{terms.nonRefundable}</strong> The recipient chooses the date and confirms their address.
              </div>
            </div>
            {terms.terms && <p>{terms.terms}</p>}
            <h2>Service-area restrictions</h2>
            <ul>
              {terms.restrictions.map((r) => <li key={r}>{r}</li>)}
            </ul>
            <label htmlFor="g-terms">
              <input id="g-terms" type="checkbox" checked={accepted} onChange={(e) => setAccepted(e.target.checked)}
                aria-invalid={fieldError('termsAccepted') ? true : undefined} />{' '}
              I accept the gift terms, including that gifts are non-refundable once sent.
            </label>
            {fieldError('termsAccepted') && <p className="small">{fieldError('termsAccepted')}</p>}
          </fieldset>
        </div>
        <aside className="card" aria-label="Gift summary">
          {added && <p className="price">{formatMoney(added.price.minor)}</p>}
          <button className="btn" type="submit" disabled={!selection || busy || added !== null}>{busy ? 'Adding...' : 'Add gift to cart'}</button>
          {added && (
            <div className="alert success" role="status">
              <div>Gift added to your cart. <Link to="/cart">Go to cart</Link></div>
            </div>
          )}
        </aside>
      </form>
    </section>
  );
}
