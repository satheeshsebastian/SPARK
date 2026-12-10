import { useCallback, useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { defaultPackagesApi, type CatalogEntry, type PackagesApi } from './Packages';
import { LoadingState } from './Profile';

type View = { status: 'loading' } | { status: 'error' } | { status: 'ready'; packages: CatalogEntry[] };

const ORDER = ['Fall', 'Spring', 'Christmas', 'Summer'];

/** One card per open collection: the first package of each, in collection order. */
export function collectionCards(packages: CatalogEntry[]): CatalogEntry[] {
  return ORDER.map((c) => packages.find((p) => p.collection === c)).filter((p): p is CatalogEntry => !!p);
}

/** SCR-001 Storefront: seasonal packages (states: default, empty, loading, error). Open collections come from the published catalog. AC-105. */
export function Storefront({ api = defaultPackagesApi }: { api?: PackagesApi }) {
  const [view, setView] = useState<View>({ status: 'loading' });
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    let cancelled = false;
    api.list().then(
      (r) => !cancelled && setView({ status: 'ready', packages: r.packages }),
      () => !cancelled && setView({ status: 'error' }),
    );
    return () => {
      cancelled = true;
    };
  }, [api, attempt]);

  const retry = useCallback(() => {
    setView({ status: 'loading' });
    setAttempt((n) => n + 1);
  }, []);

  if (view.status === 'loading') return <LoadingState label="Storefront: loading state" text="Loading collections..." />;

  if (view.status === 'error') {
    return (
      <section aria-label="Storefront: error state">
        <div className="alert error" role="alert">
          <div>
            <strong>Something went wrong.</strong> We could not load the collections.{' '}
            <button className="btn small" type="button" onClick={retry}>Retry</button>
          </div>
        </div>
      </section>
    );
  }

  const cards = collectionCards(view.packages);

  if (cards.length === 0) {
    return (
      <section aria-label="Storefront: empty state">
        <div className="empty card">
          <svg className="art" viewBox="0 0 160 100" role="img" aria-label="Decorative empty-state illustration">
            <rect width="160" height="100" rx="12" fill="var(--accent-soft)" />
            <polygon points="80,18 88,44 116,44 94,60 102,86 80,70 58,86 66,60 44,44 72,44" fill="var(--color-gold)" />
          </svg>
          <h2>No collection is open for booking right now</h2>
          <p className="muted">Booking windows open by season. Browse the gallery to plan ahead.</p>
          <Link className="btn" to="/gallery">Open the gallery</Link>
        </div>
      </section>
    );
  }

  return (
    <section aria-label="Storefront: default state">
      <h1>Seasonal decorating, done for you</h1>
      <p className="lead">
        Choose a seasonal package for your home. We bring the items, style the interior and exterior, and take it down after.
      </p>
      <div className="row">
        <Link className="btn" to="/packages">Browse packages</Link>
        <Link className="btn secondary" to="/signin">Sign in</Link>
        <Link className="btn secondary" to="/gallery">See the gallery</Link>
      </div>
      <h2>Collections open now</h2>
      <div className="grid cols-4">
        {cards.map((p) => (
          <div key={p.collection} className="card" data-collection={p.collection}>
            <span className="tag">{p.collection}</span>
            <h3>{p.name}</h3>
            {p.summary && <p className="small muted">{p.summary}</p>}
          </div>
        ))}
      </div>
      <h2>How it works</h2>
      <ol className="steps">
        <li>Pick a package</li>
        <li>Interior, exterior or both</li>
        <li>Choose tier, rooms and add-ons</li>
        <li>Book and pay</li>
      </ol>
      <nav className="next-panel" aria-label="Next steps in the flow">
        <ul>
          <li><Link to="/register">Create account</Link></li>
          <li><Link to="/packages">Package catalog</Link></li>
          <li><Link to="/gallery">Gallery: what each package includes</Link></li>
        </ul>
      </nav>
    </section>
  );
}
