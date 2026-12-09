import { useCallback, useEffect, useState } from 'react';
import { Link, Navigate } from 'react-router-dom';
import { AssistantPanel, type AssistantReplyData } from '../components/AssistantPanel';
import { LoadingState, UnauthorizedError, authHeaders } from './Profile';

export interface AssistantApi {
  start: () => Promise<{ sessionId: string; greeting: string }>;
  send: (sessionId: string, text: string) => Promise<AssistantReplyData>;
}

async function readJson<T>(res: Response, failure: string): Promise<T> {
  if (res.status === 401) throw new UnauthorizedError();
  if (!res.ok) throw new Error(failure);
  return (await res.json()) as T;
}

export const defaultAssistantApi: AssistantApi = {
  async start() {
    return readJson(await fetch('/api/v1/assistant/sessions', { method: 'POST', headers: authHeaders() }), 'Could not start the assistant');
  },
  async send(sessionId, text) {
    const res = await fetch(`/api/v1/assistant/sessions/${encodeURIComponent(sessionId)}/messages`, {
      method: 'POST',
      headers: authHeaders({ 'Content-Type': 'application/json' }),
      body: JSON.stringify({ text }),
    });
    return readJson(res, 'The assistant could not answer');
  },
};

type State =
  | { view: 'loading' }
  | { view: 'default'; sessionId: string; greeting: string }
  | { view: 'error' }
  | { view: 'signedOut' };

/** SCR-032 Chat assistant (states: default, loading, error). AC-080, AC-081, AC-082. */
export function Assistant({ api = defaultAssistantApi }: { api?: AssistantApi }) {
  const [state, setState] = useState<State>({ view: 'loading' });
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    let cancelled = false;
    api.start().then(
      (s) => !cancelled && setState({ view: 'default', sessionId: s.sessionId, greeting: s.greeting }),
      (e: unknown) => !cancelled && setState(e instanceof UnauthorizedError ? { view: 'signedOut' } : { view: 'error' }),
    );
    return () => {
      cancelled = true;
    };
  }, [api, attempt]);

  const signedOut = useCallback(() => setState({ view: 'signedOut' }), []);

  if (state.view === 'signedOut') return <Navigate to="/signin" replace />;
  if (state.view === 'loading') return <LoadingState label="Chat assistant: loading state" text="Loading the assistant..." />;
  if (state.view === 'error')
    return (
      <section aria-label="Chat assistant: error state">
        <h1>Chat assistant</h1>
        <div className="alert error" role="alert">
          <div>
            <strong>Something went wrong.</strong> The assistant is unavailable right now. You can still browse and book, or talk to our team.{' '}
            <Link className="btn small" to="/handoff">Contact staff</Link>
          </div>
        </div>
        <button
          type="button"
          className="btn"
          onClick={() => {
            setState({ view: 'loading' });
            setAttempt((n) => n + 1);
          }}
        >
          Try again
        </button>
      </section>
    );

  return (
    <section aria-label="Chat assistant: default state">
      <h1>Chat assistant</h1>
      <p className="muted">
        Ask for package ideas, prices or edits. The assistant follows the same pricing and package rules as the site; it cannot take payments or refunds.
      </p>
      <AssistantPanel greeting={state.greeting} send={(text) => api.send(state.sessionId, text)} onSignedOut={signedOut} />
    </section>
  );
}
