import { useEffect, useRef, useState, type FormEvent } from 'react';
import { Link, Navigate, useSearchParams } from 'react-router-dom';
import { Field } from '../components/Field';
import { LoadingState, UnauthorizedError, authHeaders } from './Profile';

/** A hand-off as the customer sees it: the summary staff will get, the location queue and, once sent, the reference. */
export interface HandoffData {
  reference: string;
  reason: string;
  reasonLabel: string;
  summary: string;
  locationName: string | null;
  email: string;
  sent: boolean;
  message: string;
}

export type HandoffResult = { status: 'ok'; handoff: HandoffData } | { status: 'invalid'; fields: Record<string, string> };

export interface HandoffApi {
  preview: (sessionId: string | null) => Promise<HandoffData>;
  send: (sessionId: string | null, note: string) => Promise<HandoffResult>;
}

export const defaultHandoffApi: HandoffApi = {
  async preview(sessionId) {
    const q = sessionId ? `?sessionId=${encodeURIComponent(sessionId)}` : '';
    const res = await fetch(`/api/v1/assistant/handoff${q}`, { headers: authHeaders() });
    if (res.status === 401) throw new UnauthorizedError();
    if (!res.ok) throw new Error('Could not prepare the hand-off');
    return (await res.json()) as HandoffData;
  },
  async send(sessionId, note) {
    const url = sessionId ? `/api/v1/assistant/sessions/${encodeURIComponent(sessionId)}/handoff` : '/api/v1/assistant/handoff';
    const res = await fetch(url, { method: 'POST', headers: authHeaders({ 'Content-Type': 'application/json' }), body: JSON.stringify({ note: note.trim() || null }) });
    if (res.status === 401) throw new UnauthorizedError();
    if (res.status === 201) return { status: 'ok', handoff: (await res.json()) as HandoffData };
    if (res.status === 400) {
      const b = (await res.json().catch(() => ({}))) as { errors?: Record<string, string> };
      return { status: 'invalid', fields: b.errors ?? { note: 'Check your note.' } };
    }
    throw new Error('Could not send the hand-off');
  },
};

type View =
  | { kind: 'loading' }
  | { kind: 'ready'; draft: HandoffData }
  | { kind: 'queued'; handoff: HandoffData }
  | { kind: 'error' }
  | { kind: 'signedOut' };

/** SCR-034 Hand off to staff (states: default, queued). AC-085: the customer sees the summary, sends it and is told which location queue has it. */
export function Handoff({ api = defaultHandoffApi }: { api?: HandoffApi }) {
  const [params] = useSearchParams();
  const sessionId = params.get('session');
  const [view, setView] = useState<View>({ kind: 'loading' });
  const [note, setNote] = useState('');
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [busy, setBusy] = useState(false);
  const [failed, setFailed] = useState(false);
  const [attempt, setAttempt] = useState(0);
  const done = useRef<HTMLDivElement>(null);

  useEffect(() => {
    let cancelled = false;
    api.preview(sessionId).then(
      (draft) => !cancelled && setView({ kind: 'ready', draft }),
      (e: unknown) => !cancelled && setView(e instanceof UnauthorizedError ? { kind: 'signedOut' } : { kind: 'error' }),
    );
    return () => {
      cancelled = true;
    };
  }, [api, sessionId, attempt]);

  useEffect(() => {
    if (view.kind === 'queued') done.current?.focus();
  }, [view.kind]);

  if (view.kind === 'signedOut') return <Navigate to="/signin" replace />;
  if (view.kind === 'loading') return <LoadingState label="Assistant: hand-off to staff: loading state" text="Preparing a summary for our team..." />;
  if (view.kind === 'error') {
    return (
      <section aria-label="Assistant: hand-off to staff: error state">
        <h1>Talk to our team</h1>
        <div className="alert error" role="alert"><div><strong>Something went wrong.</strong> We could not prepare the hand-off.</div></div>
        <button type="button" className="btn" onClick={() => { setView({ kind: 'loading' }); setAttempt((n) => n + 1); }}>Try again</button>
      </section>
    );
  }
  if (view.kind === 'queued') {
    const h = view.handoff;
    return (
      <section aria-label="Assistant: hand-off to staff: queued state">
        <h1>We have your request</h1>
        <div ref={done} tabIndex={-1}>
          <div className="alert success" role="status">
            Reference {h.reference} is in the {h.locationName ?? 'customer care'} queue. We will email {h.email}.
          </div>
          <p className="small muted">{h.message}</p>
          <Link className="btn" to="/">Back to home</Link>
        </div>
      </section>
    );
  }

  const draft = view.draft;
  const submit = async (e: FormEvent) => {
    e.preventDefault();
    if (busy) return;
    setBusy(true);
    setFailed(false);
    setErrors({});
    try {
      const r = await api.send(sessionId, note);
      if (r.status === 'ok') setView({ kind: 'queued', handoff: r.handoff });
      else setErrors(r.fields);
    } catch (err) {
      if (err instanceof UnauthorizedError) setView({ kind: 'signedOut' });
      else setFailed(true);
    } finally {
      setBusy(false);
    }
  };

  return (
    <section aria-label="Assistant: hand-off to staff: default state">
      <h1>Talk to our team</h1>
      <div className="card" style={{ maxWidth: 640 }}>
        <p>
          I cannot finish this, so I will pass it to the <strong>{draft.locationName ?? 'customer care'}</strong> team with a summary of our chat.
        </p>
        <div className="card flat">
          <p className="small"><strong>Summary for staff</strong><br />{draft.summary}</p>
        </div>
        {failed && <div className="alert error" role="alert"><strong>Something went wrong.</strong> Your request was not sent. Please try again.</div>}
        <form onSubmit={(e) => void submit(e)} noValidate>
          <Field
            id="ho-note"
            label="Anything to add?"
            error={errors.note}
            render={(aria) => <textarea {...aria} value={note} maxLength={500} onChange={(ev) => setNote(ev.target.value)} />}
          />
          <p className="small muted">Please do not include card details. Payment happens only on the secure checkout page.</p>
          <button className="btn" type="submit" disabled={busy}>Send to staff</button>
        </form>
      </div>
    </section>
  );
}
