import { useCallback, useEffect, useState } from 'react';
import { Link, Navigate, useSearchParams } from 'react-router-dom';
import type { AssistantReplyData, AssistantSuggestionData } from '../components/AssistantPanel';
import { defaultAssistantApi } from './Assistant';
import { formatMoney } from './Packages';
import { LoadingState, UnauthorizedError, authHeaders } from './Profile';

/** `GET /assistant/sessions/{id}/cart`: the suggestion waiting for a go-ahead, or the cart line this chat added. Nothing is ever ordered here (AC-083). */
export interface AssistantCartSummary {
  suggestion: AssistantSuggestionData | null;
  inCart: boolean;
  lineId: string | null;
  checkoutPath: string;
  orderPlaced: boolean;
}

export interface AssistantCartApi {
  cart: (sessionId: string) => Promise<AssistantCartSummary>;
  send: (sessionId: string, text: string) => Promise<AssistantReplyData>;
}

export const defaultAssistantCartApi: AssistantCartApi = {
  async cart(sessionId) {
    const res = await fetch(`/api/v1/assistant/sessions/${encodeURIComponent(sessionId)}/cart`, { headers: authHeaders() });
    if (res.status === 401) throw new UnauthorizedError();
    if (!res.ok) throw new Error('Could not load the assistant suggestion');
    return (await res.json()) as AssistantCartSummary;
  },
  send: (sessionId, text) => defaultAssistantApi.send(sessionId, text),
};

type View =
  | { kind: 'loading' }
  | { kind: 'ready'; summary: AssistantCartSummary }
  | { kind: 'error' }
  | { kind: 'signedOut' };

const SCOPE_TEXT = { INTERIOR: 'interior only', EXTERIOR: 'exterior only', BOTH: 'interior + exterior' } as const;
const tierName = (t: string) => (t ? t.charAt(0) + t.slice(1).toLowerCase() : '');

/**
 * SCR-033 Assistant: package suggestion and cart edit (states: default, error). AC-083, AC-084, AC-085, AC-086.
 * Edits go through the assistant, which applies the cart's own rules; this page only shows the result and links to the normal secure checkout.
 */
export function AssistantCart({ api = defaultAssistantCartApi }: { api?: AssistantCartApi }) {
  const [params] = useSearchParams();
  const sessionId = params.get('session') ?? '';
  const [view, setView] = useState<View>({ kind: 'loading' });
  const [notice, setNotice] = useState<string | null>(null);
  const [done, setDone] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [attempt, setAttempt] = useState(0);

  const load = useCallback(async () => {
    const summary = await api.cart(sessionId);
    setView({ kind: 'ready', summary });
  }, [api, sessionId]);

  useEffect(() => {
    if (!sessionId) return;
    let cancelled = false;
    api.cart(sessionId).then(
      (summary) => !cancelled && setView({ kind: 'ready', summary }),
      (e: unknown) => !cancelled && setView(e instanceof UnauthorizedError ? { kind: 'signedOut' } : { kind: 'error' }),
    );
    return () => {
      cancelled = true;
    };
  }, [api, sessionId, attempt]);

  const ask = async (text: string) => {
    setBusy(true);
    setNotice(null);
    setDone(null);
    try {
      const reply = await api.send(sessionId, text);
      if (reply.cartChanged) setDone('It is in your cart. Payment happens only on the secure checkout page.');
      else if (!reply.suggestion) setNotice(reply.text);
      await load();
    } catch (e) {
      if (e instanceof UnauthorizedError) setView({ kind: 'signedOut' });
      else setNotice('That edit did not go through. Your selection was kept. Please try again.');
    } finally {
      setBusy(false);
    }
  };

  if (!sessionId) {
    return (
      <section aria-label="Assistant suggestion: default state">
        <h1>Assistant suggestion</h1>
        <div className="empty card">
          <h2>No suggestion yet</h2>
          <p className="muted">Chat with the assistant first, then come back to review and edit what it suggested.</p>
          <Link className="btn" to="/assistant">Open the assistant</Link>
        </div>
      </section>
    );
  }
  if (view.kind === 'signedOut') return <Navigate to="/signin" replace />;
  if (view.kind === 'loading') return <LoadingState label="Assistant suggestion: loading state" text="Loading the suggestion..." />;
  if (view.kind === 'error') {
    return (
      <section aria-label="Assistant suggestion: error state">
        <h1>Assistant suggestion</h1>
        <div className="alert error" role="alert">
          <div><strong>Something went wrong.</strong> We could not load the suggestion.</div>
        </div>
        <button type="button" className="btn" onClick={() => { setView({ kind: 'loading' }); setAttempt((n) => n + 1); }}>Try again</button>
      </section>
    );
  }

  const { suggestion: s, inCart, checkoutPath } = view.summary;
  const addOns = s?.addOns.map((a) => (a.qty > 1 ? `${a.name} x${a.qty}` : a.name)).join(', ');

  return (
    <section aria-label={notice ? 'Assistant suggestion: error state' : 'Assistant suggestion: default state'}>
      <h1>Assistant suggestion</h1>
      {notice && <div className="alert warn" role="alert"><div>{notice}</div></div>}
      {done && <div className="alert success" role="status">{done}</div>}
      <div className="layout-2">
        <section className="card" aria-label="Selection">
          {s ? (
            <>
              <h2>{s.packageName}: {SCOPE_TEXT[s.scope]}, {tierName(s.tier)}</h2>
              <p className="small muted">
                Priced by the same engine as the site: {formatMoney(s.price.minor)}
                {s.rooms !== null ? ` with ${s.rooms} ${s.rooms === 1 ? 'room' : 'rooms'}` : ''}.{addOns ? ` Add-ons: ${addOns}.` : ''}
              </p>
              {s.includes.length > 0 && <ul>{s.includes.map((line) => <li key={line}>{line}</li>)}</ul>}
              <div className="row">
                {inCart ? (
                  <>
                    <Link className="btn" to={checkoutPath}>Go to secure checkout</Link>
                    <Link className="btn secondary" to="/cart">View your cart</Link>
                  </>
                ) : (
                  <button className="btn" type="button" disabled={busy} onClick={() => void ask('Add it to my cart')}>Add to cart</button>
                )}
                <button className="btn secondary" type="button" disabled={busy} onClick={() => void ask('Make it Premium')}>Change to Premium</button>
                <button className="btn secondary" type="button" disabled={busy} onClick={() => void ask('Make it exterior only')}>Exterior only</button>
              </div>
            </>
          ) : (
            <>
              <h2>Nothing selected yet</h2>
              <p className="muted">Tell the assistant your season, home and budget and it will suggest a package.</p>
              <Link className="btn" to="/assistant">Back to the assistant</Link>
            </>
          )}
        </section>
        <aside className="card" aria-label="Rules applied">
          <h2>Rules applied</h2>
          <ul className="small">
            <li>Min 3 rooms for interior</li>
            <li>Discounts stack up to the cap</li>
            <li>Payment only on checkout</li>
          </ul>
        </aside>
      </div>
    </section>
  );
}
