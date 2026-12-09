import { useCallback, useEffect, useState, type ReactNode } from 'react';
import { Link } from 'react-router-dom';
import type { PageState, Result } from './operationsApi';

/** Loads a staff resource and maps the result to a page state; `reload` refetches without the loading flash. */
export function usePage<T>(load: () => Promise<Result<T>>, key: unknown): [PageState<T>, () => Promise<void>, (v: T) => void] {
  const [state, setState] = useState<PageState<T>>({ kind: 'loading' });
  const map = (r: Result<T>): PageState<T> => (r.kind === 'invalid' || r.kind === 'rule' ? { kind: 'error' } : r);
  useEffect(() => {
    let cancelled = false;
    load()
      .then((r) => !cancelled && setState(map(r)))
      .catch(() => !cancelled && setState({ kind: 'error' }));
    return () => {
      cancelled = true;
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [key]);
  const reload = useCallback(async () => {
    try {
      setState(map(await load()));
    } catch {
      setState({ kind: 'error' });
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [key]);
  return [state, reload, (v: T) => setState({ kind: 'ok', value: v })];
}

/** Renders loading / forbidden / unauthenticated / error / not-found for a staff operations page; returns null when the page should render its own content. */
export function stateShell(state: PageState<unknown>, title: string, loadingText: string): ReactNode {
  if (state.kind === 'ok') return null;
  if (state.kind === 'loading') {
    return (
      <section data-state="loading" aria-label={`${title}: loading state`}>
        <div role="status" aria-live="polite" aria-busy="true">
          <p className="muted">{loadingText}</p>
          <div className="skeleton" style={{ height: 28, width: '60%' }} />
          <div className="skeleton" style={{ height: 120 }} />
        </div>
      </section>
    );
  }
  if (state.kind === 'forbidden') {
    return (
      <section data-state="forbidden" aria-label={`${title}: forbidden state`}>
        <div className="empty">
          <h1>Not permitted (403)</h1>
          <p className="muted">Your role cannot open this page.</p>
        </div>
      </section>
    );
  }
  if (state.kind === 'notfound') {
    return (
      <section data-state="notfound" aria-label={`${title}: not found state`}>
        <div className="empty">
          <h1>Order not found</h1>
          <p className="muted">It may belong to another location.</p>
          <Link className="btn secondary" to="/admin/bookings">Back to bookings</Link>
        </div>
      </section>
    );
  }
  return (
    <section data-state="error" aria-label={`${title}: error state`}>
      <h1>{title}</h1>
      <div className="alert error" role="alert">
        {state.kind === 'unauthenticated' ? <>Sign in to continue. <Link to="/staff/signin">Staff sign-in</Link></> : 'We could not load this page. Please try again.'}
      </div>
    </section>
  );
}
