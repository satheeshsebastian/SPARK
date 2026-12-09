import { Link } from 'react-router-dom';

export type ErrorKind = 'notfound' | 'forbidden' | 'servererror' | 'offline';

/** SCR-036 Errors and offline (states: notfound, forbidden, servererror, offline). */
export function Errors({
  kind = 'notfound',
  referenceId,
  onRetry,
}: {
  kind?: ErrorKind;
  referenceId?: string;
  onRetry?: () => void;
}) {
  return (
    <section data-state={kind} aria-label={`Error and system pages: ${kind} state`}>
      <div className="empty">
        {kind === 'notfound' && (
          <>
            <h1>Page not found (404)</h1>
            <p className="muted">The page may have moved. Try the gallery or go home.</p>
            <Link className="btn" to="/">
              Go to storefront
            </Link>
          </>
        )}
        {kind === 'forbidden' && (
          <>
            <h1>You do not have access (403)</h1>
            <p className="muted">This area is for SPARK staff. Customer accounts cannot open staff pages.</p>
            <Link className="btn" to="/home">
              Back to your home
            </Link>
          </>
        )}
        {kind === 'servererror' && (
          <>
            <h1>We hit a problem (500)</h1>
            <p className="muted">
              It is on us. Please try again.{referenceId ? ` Reference ID: ${referenceId}.` : ''}
            </p>
            <button type="button" className="btn" onClick={onRetry}>
              Try again
            </button>
          </>
        )}
        {kind === 'offline' && (
          <>
            <h1>You are offline</h1>
            <p className="muted">Check your connection. Anything you typed is kept on this device.</p>
            <button type="button" className="btn" onClick={onRetry}>
              Retry
            </button>
          </>
        )}
      </div>
    </section>
  );
}
