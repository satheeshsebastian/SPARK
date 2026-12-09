import { useRef, useState, type FormEvent } from 'react';
import { Link } from 'react-router-dom';
import { formatMoney } from '../pages/Packages';
import type { Money } from '../pages/PlanTiers';
import { UnauthorizedError } from '../pages/Profile';

/** A priced package selection the assistant proposes; the price comes from the same pricing engine as the configurator (AC-082). */
export interface AssistantSuggestionData {
  packageId: string;
  packageName: string;
  collection: string;
  scope: 'INTERIOR' | 'EXTERIOR' | 'BOTH';
  tier: string;
  rooms: number | null;
  addOns: { addOnId: string; name: string; qty: number }[];
  price: Money;
  includes: string[];
}

/** One answer of `POST /assistant/sessions/{id}/messages`. `cartChanged` is true only after the customer directed a change (AC-081). */
export interface AssistantReplyData {
  text: string;
  suggestion: AssistantSuggestionData | null;
  cartChanged: boolean;
  lineId: string | null;
  checkoutPath: string | null;
}

interface Entry {
  id: number;
  role: 'me' | 'assistant';
  text: string;
  suggestion?: AssistantSuggestionData | null;
  cartChanged?: boolean;
  checkoutPath?: string | null;
}

const SCOPE_TEXT = { INTERIOR: 'interior only', EXTERIOR: 'exterior only', BOTH: 'interior + exterior' } as const;
const tierName = (t: string) => (t ? t.charAt(0) + t.slice(1).toLowerCase() : '');

function SuggestionCard({ s, busy, last, onAsk }: { s: AssistantSuggestionData; busy: boolean; last: boolean; onAsk: (text: string) => void }) {
  const addOns = s.addOns.map((a) => (a.qty > 1 ? `${a.name} x${a.qty}` : a.name)).join(', ');
  return (
    <section className="card flat" aria-label="Suggested package">
      <h3>{s.packageName}: {SCOPE_TEXT[s.scope]}, {tierName(s.tier)}</h3>
      <p className="small muted">
        Priced by the same engine as the site: {formatMoney(s.price.minor)}
        {s.rooms !== null ? ` with ${s.rooms} ${s.rooms === 1 ? 'room' : 'rooms'}` : ''}.{addOns ? ` Add-ons: ${addOns}.` : ''}
      </p>
      {s.includes.length > 0 && (
        <ul className="small">
          {s.includes.map((line) => <li key={line}>{line}</li>)}
        </ul>
      )}
      {last && (
        <div className="row">
          <button type="button" className="btn small" disabled={busy} onClick={() => onAsk('Add it to my cart')}>Add to cart</button>
          <button type="button" className="btn small secondary" disabled={busy} onClick={() => onAsk('Make it Premium')}>Change to Premium</button>
          <button type="button" className="btn small secondary" disabled={busy} onClick={() => onAsk('Make it exterior only')}>Exterior only</button>
        </div>
      )}
    </section>
  );
}

/**
 * The chat itself (SCR-032 default state): log, message box, suggestion cards and the hand-off link. It only shows what the server answers;
 * the cart changes only when the customer sends an instruction such as "add it" (AC-081).
 */
export function AssistantPanel({ greeting, send, onSignedOut }: {
  greeting: string;
  send: (text: string) => Promise<AssistantReplyData>;
  onSignedOut?: () => void;
}) {
  const nextId = useRef(1);
  const [entries, setEntries] = useState<Entry[]>([{ id: 0, role: 'assistant', text: greeting }]);
  const [text, setText] = useState('');
  const [busy, setBusy] = useState(false);
  const [failed, setFailed] = useState(false);

  const ask = async (message: string) => {
    const trimmed = message.trim();
    if (!trimmed || busy) return;
    setEntries((e) => [...e, { id: nextId.current++, role: 'me', text: trimmed }]);
    setText('');
    setFailed(false);
    setBusy(true);
    try {
      const r = await send(trimmed);
      setEntries((e) => [...e, { id: nextId.current++, role: 'assistant', text: r.text, suggestion: r.suggestion, cartChanged: r.cartChanged, checkoutPath: r.checkoutPath }]);
    } catch (err) {
      if (err instanceof UnauthorizedError) onSignedOut?.();
      else setFailed(true);
    } finally {
      setBusy(false);
    }
  };

  const submit = (ev: FormEvent) => {
    ev.preventDefault();
    void ask(text);
  };

  const lastSuggestion = [...entries].reverse().find((e) => e.role === 'assistant' && e.suggestion)?.id;

  return (
    <section className="card" aria-label="Chat">
      <div id="chat-log" role="log" aria-live="polite" className="chat">
        {entries.map((e) => (
          <div key={e.id} className={e.role === 'me' ? 'bubble me' : 'bubble'}>
            <p style={{ margin: 0 }}>{e.text}</p>
            {e.suggestion && <SuggestionCard s={e.suggestion} busy={busy} last={e.id === lastSuggestion && !e.cartChanged} onAsk={(m) => void ask(m)} />}
            {e.cartChanged && (
              <p className="small" style={{ marginBottom: 0 }}>
                <Link to="/cart">View your cart</Link>{' '}
                <Link to={e.checkoutPath ?? '/checkout'}>Go to checkout</Link>
              </p>
            )}
          </div>
        ))}
        {busy && <p className="muted small" role="status">The assistant is typing...</p>}
      </div>
      {failed && (
        <div className="alert error" role="alert">
          <div>
            <strong>Something went wrong.</strong> The assistant is unavailable right now. You can still browse and book, or talk to our team.{' '}
            <Link className="btn small" to="/handoff">Contact staff</Link>
          </div>
        </div>
      )}
      <form id="chat-form" className="row" onSubmit={submit}>
        <label className="visually-hidden" htmlFor="chat-in">Your message</label>
        <input id="chat-in" placeholder="Ask about packages..." value={text} maxLength={1000} onChange={(ev) => setText(ev.target.value)} />
        <button className="btn" type="submit" disabled={busy || text.trim().length === 0}>Send</button>
      </form>
      <p className="small"><Link to="/handoff">Talk to a person instead</Link></p>
    </section>
  );
}
