import { useCallback, useEffect, useState } from 'react';
import { Link, Navigate } from 'react-router-dom';
import { PackageImage, formatMoney, type CatalogEntry } from './Packages';
import { LoadingState, UnauthorizedError, authHeaders } from './Profile';

export interface HomeOffer {
  id: string;
  name: string;
  points: number;
  value: { minor: number };
}

export interface HomeFeedData {
  firstName: string | null;
  newUser: boolean;
  scope: 'MATCHED' | 'ALL';
  interests: { roomTypes: string[]; styles: string[]; colors: string[] };
  points: { balance: number };
  offers: HomeOffer[];
  count: number;
  packages: CatalogEntry[];
}

export interface HomeApi {
  load: () => Promise<HomeFeedData>;
}

export const defaultHomeApi: HomeApi = {
  async load() {
    const res = await fetch('/api/v1/me/home-feed', { headers: authHeaders() });
    if (res.status === 401) throw new UnauthorizedError();
    if (!res.ok) throw new Error('Could not load the home feed');
    return (await res.json()) as HomeFeedData;
  },
};

const num = (n: number) => n.toLocaleString('en-US');

type View = { status: 'loading' } | { status: 'error' } | { status: 'signedOut' } | { status: 'ready'; data: HomeFeedData };

/** The stated interests as the heading list, styles first then rooms and colors. */
export function interestLabel(i: HomeFeedData['interests']): string {
  return [...i.styles, ...i.roomTypes, ...i.colors].join(', ');
}

/** SCR-004 Home (personalized): points, eligible offers and packages matching stated interests; browse everything (states: default, new-user, loading, error). AC-104, AC-105. */
export function Home({ api = defaultHomeApi }: { api?: HomeApi }) {
  const [view, setView] = useState<View>({ status: 'loading' });
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    let cancelled = false;
    api.load().then(
      (data) => !cancelled && setView({ status: 'ready', data }),
      (e: unknown) => !cancelled && setView(e instanceof UnauthorizedError ? { status: 'signedOut' } : { status: 'error' }),
    );
    return () => {
      cancelled = true;
    };
  }, [api, attempt]);

  const retry = useCallback(() => {
    setView({ status: 'loading' });
    setAttempt((n) => n + 1);
  }, []);

  if (view.status === 'signedOut') return <Navigate to="/signin" replace />;
  if (view.status === 'loading') return <LoadingState label="Home: loading state" text="Loading your home..." />;

  if (view.status === 'error') {
    return (
      <section aria-label="Home: error state">
        <div className="alert error" role="alert">
          <div>
            <strong>Something went wrong.</strong> We could not load your recommendations. Packages are still available.{' '}
            <Link className="btn small" to="/packages">Browse packages</Link>{' '}
            <button className="btn small secondary" type="button" onClick={retry}>Try again</button>
          </div>
        </div>
      </section>
    );
  }

  const { data } = view;

  if (data.newUser) {
    return (
      <section aria-label="Home: new-user state">
        <h1>Welcome to SPARK</h1>
        <div className="empty card">
          <svg className="art" viewBox="0 0 160 100" role="img" aria-label="Decorative empty-state illustration">
            <rect width="160" height="100" rx="12" fill="var(--accent-soft)" />
            <polygon points="80,18 88,44 116,44 94,60 102,86 80,70 58,86 66,60 44,44 72,44" fill="var(--color-gold)" />
          </svg>
          <h2>Let us find your first package</h2>
          <p className="muted">Tell us about your home and style, or browse the seasonal packages.</p>
          <Link className="btn" to="/packages">Browse packages</Link>{' '}
          <Link className="btn secondary" to="/account/homes">Add my home</Link>
        </div>
      </section>
    );
  }

  const labels = interestLabel(data.interests);

  return (
    <section aria-label="Home: default state">
      <h1>{data.firstName ? `Hello, ${data.firstName}` : 'Hello'}</h1>
      <div className="grid cols-3">
        <div className="card kpi">
          <span className="small muted">Your points</span>
          <strong>{num(data.points.balance)}</strong>
          <Link to="/loyalty">View activity</Link>
        </div>
        <div className="card">
          <h2>Offers</h2>
          {data.offers.length === 0 ? (
            <p className="small muted">No rewards are ready to redeem yet. Earn points on every completed service.</p>
          ) : (
            <ul className="small">
              {data.offers.map((o) => (
                <li key={o.id}>{o.name} ({num(o.points)} pts, worth {formatMoney(o.value.minor)})</li>
              ))}
            </ul>
          )}
          <Link to="/loyalty">Redeem points</Link>
        </div>
        <div className="card">
          <h2>Your cart</h2>
          <p className="small">Review your plan, then book and pay.</p>
          <Link to="/cart">Open the cart</Link>
        </div>
      </div>
      <h2>{labels ? `Picked for your style: ${labels}` : 'Picked for you'}</h2>
      {data.packages.length === 0 ? (
        <div className="empty card">
          <p className="muted">No packages match your stated interests right now. Browse every package to see what is open.</p>
        </div>
      ) : (
        <div className="grid cols-2">
          {data.packages.map((p) => (
            <article key={p.id} className="card design-card" data-collection={p.collection}>
              <PackageImage entry={p} />
              <div className="body">
                <span className="tag">{p.collection}</span>
                <h2 style={{ fontSize: 'var(--fs-lg)' }}>{p.name}</h2>
                {p.summary && <p className="small muted">{p.summary}</p>}
                <p className="small">
                  {p.fromPrice.interior !== null && (
                    <>Interior from <strong>{formatMoney(p.fromPrice.interior)}</strong> ({p.defaultRooms} rooms)</>
                  )}
                  {p.fromPrice.interior !== null && p.fromPrice.exterior !== null && <> &middot; </>}
                  {p.fromPrice.exterior !== null && <>Exterior from <strong>{formatMoney(p.fromPrice.exterior)}</strong></>}
                </p>
                <p className="small">Interior only, exterior only or both. Tiers: {p.tiers.join(', ')}.</p>
                <div className="row">
                  <Link className="btn small" to={`/packages/${p.id}`} aria-label={`View contents of ${p.name}`}>View contents</Link>
                  <Link className="btn small secondary" to="/gift" aria-label={`Gift ${p.name}`}>Gift</Link>
                </div>
              </div>
            </article>
          ))}
        </div>
      )}
      <p>
        <Link className="btn secondary" to="/packages">Browse all packages</Link>{' '}
        <Link className="btn secondary" to="/assistant">Ask the assistant</Link>
      </p>
      <nav className="next-panel" aria-label="Next steps in the flow">
        <ul>
          <li><Link to="/account/profile">Account: contact details</Link></li>
          <li><Link to="/orders">Orders</Link></li>
        </ul>
      </nav>
    </section>
  );
}
