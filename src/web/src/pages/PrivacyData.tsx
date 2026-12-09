import { useEffect, useRef, useState, type FormEvent } from 'react';
import { Link, Navigate } from 'react-router-dom';
import { LoadingState, UnauthorizedError, authHeaders, sessionCredential } from './Profile';

export type DeleteResult = { status: 'ok' } | { status: 'blocked'; message: string };

/** Confirms the session is valid before showing the controls (401 sends the customer to sign in). */
export async function loadPrivacy(): Promise<void> {
  const res = await fetch('/api/v1/me/profile', { headers: authHeaders() });
  if (res.status === 401) throw new UnauthorizedError();
  if (!res.ok) throw new Error('Could not load privacy settings');
}

/** POST /me/privacy/export (identity contract). */
export async function requestExport(): Promise<void> {
  const res = await fetch('/api/v1/me/privacy/export', { method: 'POST', headers: authHeaders() });
  if (res.status === 401) throw new UnauthorizedError();
  if (!res.ok) throw new Error('Could not request export');
}

/** POST /me/privacy/delete; 409 means something (for example open orders) must be finished first. */
export async function requestDelete(): Promise<DeleteResult> {
  const res = await fetch('/api/v1/me/privacy/delete', {
    method: 'POST',
    headers: authHeaders({ 'Content-Type': 'application/json' }),
    body: JSON.stringify({ confirm: true }),
  });
  if (res.status === 401) throw new UnauthorizedError();
  if (res.status === 409) {
    const b = (await res.json()) as { message?: string };
    return { status: 'blocked', message: b.message ?? 'Your account cannot be deleted yet.' };
  }
  if (!res.ok) throw new Error('Could not delete account');
  return { status: 'ok' };
}

type View = 'loading' | 'default' | 'error';

/** SCR-035 Privacy and data (states: default, loading, error). AC-102, AC-103. */
export function PrivacyData({ load = loadPrivacy, exportData = requestExport, deleteAccount = requestDelete }: {
  load?: () => Promise<void>;
  exportData?: () => Promise<void>;
  deleteAccount?: () => Promise<DeleteResult>;
}) {
  const [view, setView] = useState<View>('loading');
  const [signedOut, setSignedOut] = useState(sessionCredential() === null);
  const [attempt, setAttempt] = useState(0);
  const [exported, setExported] = useState(false);
  const [showDelete, setShowDelete] = useState(false);
  const [understood, setUnderstood] = useState(false);
  const [busy, setBusy] = useState(false);
  const [blocked, setBlocked] = useState<string | null>(null);
  const [deleted, setDeleted] = useState(false);
  const exportRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    if (signedOut) return;
    let cancelled = false;
    load().then(
      () => {
        if (!cancelled) setView('default');
      },
      (e: unknown) => {
        if (cancelled) return;
        if (e instanceof UnauthorizedError) setSignedOut(true);
        else setView('error');
      },
    );
    return () => {
      cancelled = true;
    };
  }, [load, signedOut, attempt]);

  useEffect(() => {
    if (exported) exportRef.current?.focus();
  }, [exported]);

  async function run(action: () => Promise<void>) {
    setBusy(true);
    try {
      await action();
    } catch (err) {
      if (err instanceof UnauthorizedError) setSignedOut(true);
      else setView('error');
    } finally {
      setBusy(false);
    }
  }

  function onExport(e: FormEvent) {
    e.preventDefault();
    void run(async () => {
      await exportData();
      setExported(true);
    });
  }

  function onDelete() {
    void run(async () => {
      const r = await deleteAccount();
      if (r.status === 'blocked') {
        setBlocked(r.message);
        return;
      }
      sessionStorage.removeItem('spark.session');
      setDeleted(true);
    });
  }

  if (deleted) {
    return (
      <section aria-label="Privacy and data: account deleted">
        <div className="alert success" role="status">Your account has been deleted. <Link to="/">Back to the home page</Link></div>
      </section>
    );
  }
  if (signedOut) return <Navigate to="/signin" replace />;
  if (view === 'loading') return <LoadingState label="Privacy and data: loading state" text="Loading privacy settings..." />;

  if (view === 'error') {
    return (
      <section aria-label="Privacy and data: error state">
        <div className="alert error" role="alert">
          <div>
            <strong>Something went wrong.</strong> Your request could not be submitted.
            <p style={{ margin: '.5rem 0 0' }}>
              <button type="button" className="btn small secondary" onClick={() => { setView('loading'); setAttempt((n) => n + 1); }}>Try again</button>
            </p>
          </div>
        </div>
      </section>
    );
  }

  return (
    <section aria-label="Privacy and data: default state">
      <h1>Privacy and your data</h1>
      <div className="chips" role="group" aria-label="Account sections">
        <Link className="chip" to="/account/profile">Contact</Link>
        <Link className="chip" to="/account/homes">Homes</Link>
        <Link className="chip" to="/account/preferences">Preferences</Link>
        <Link className="chip on" to="/account/privacy" aria-current="true">Privacy and data</Link>
      </div>
      <div className="grid cols-2">
        <section className="card">
          <h2>Protected</h2>
          <ul>
            <li>Your profile, addresses and preferences are encrypted in transit and at rest.</li>
            <li>We keep personal data out of application logs.</li>
            <li>We never store card numbers. Payments happen on the provider&apos;s page.</li>
          </ul>
        </section>
        <section className="card">
          <h2>Your choices</h2>
          <form onSubmit={onExport}>
            <button className="btn secondary" type="submit" disabled={busy}>Request my data export</button>
          </form>
          {exported && (
            <div ref={exportRef} tabIndex={-1}>
              <div className="alert success" role="status">Export requested. We will email a download link within 7 days.</div>
            </div>
          )}
          <hr />
          <button type="button" className="btn danger" aria-expanded={showDelete} aria-controls="del-confirm" onClick={() => setShowDelete((s) => !s)}>
            Delete my account
          </button>
          {showDelete && (
            <div id="del-confirm" className="stack" style={{ marginTop: '1rem' }}>
              <div className="alert warning" role="status">
                <strong>This cannot be undone.</strong> Open orders must be completed or cancelled first. Order records required by law are kept without personal details.
              </div>
              {blocked && <div className="alert error" role="alert">{blocked}</div>}
              <label className="check" htmlFor="del-ok">
                <input type="checkbox" id="del-ok" name="del-ok" checked={understood} onChange={(e) => setUnderstood(e.target.checked)} />
                <span>I understand and want to delete my account.</span>
              </label>
              <button type="button" className="btn danger" disabled={!understood || busy} onClick={onDelete}>Confirm deletion</button>
            </div>
          )}
        </section>
      </div>
    </section>
  );
}
