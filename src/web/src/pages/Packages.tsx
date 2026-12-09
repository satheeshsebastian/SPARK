import { useCallback, useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { LoadingState } from './Profile';

export interface CatalogEntry {
  id: string;
  name: string;
  collection: string;
  imageUrl: string | null;
  altText: string | null;
  summary: string;
  fromPrice: { interior: number | null; exterior: number | null };
  defaultRooms: number;
  tiers: string[];
  roomTypes: string[];
  exteriorAreas: string[];
  interiorItems: string[];
  exteriorItems: string[];
}

export interface CatalogFilters {
  season?: string;
  roomType?: string;
  exteriorArea?: string;
  style?: string;
}

export interface CatalogList {
  count: number;
  packages: CatalogEntry[];
}

export interface PackagesApi {
  list: (filters?: CatalogFilters) => Promise<CatalogList>;
}

export const defaultPackagesApi: PackagesApi = {
  async list(filters = {}) {
    const q = new URLSearchParams();
    for (const [k, v] of Object.entries(filters)) if (v) q.set(k, v);
    const qs = q.toString();
    const res = await fetch(`/api/v1/catalog/packages${qs ? `?${qs}` : ''}`);
    if (!res.ok) throw new Error('Could not load packages');
    return (await res.json()) as CatalogList;
  },
};

/** Minor units (cents) to a US dollar string. */
export function formatMoney(cents: number): string {
  return (cents / 100).toLocaleString('en-US', { style: 'currency', currency: 'USD' });
}

export const COLLECTIONS = ['Fall', 'Spring', 'Christmas', 'Summer'];

/** Package image with the descriptive alt text from the catalog; a labelled placeholder when the package has no image. */
export function PackageImage({ entry, part }: { entry: Pick<CatalogEntry, 'name' | 'imageUrl' | 'altText'>; part?: string }) {
  if (entry.imageUrl && entry.altText) {
    return <img className="art" src={entry.imageUrl} alt={entry.altText} loading="lazy" style={{ width: '100%', height: 150, objectFit: 'cover' }} />;
  }
  return (
    <svg className="art" viewBox="0 0 320 150" role="img" aria-label={`${entry.name}${part ? ` ${part}` : ''} photo placeholder`}>
      <rect width="320" height="150" fill="var(--accent-soft)" />
      <rect x="40" y="48" width="240" height="90" fill="#fff" stroke="var(--accent)" strokeWidth="2" />
      <polygon points="30,50 160,6 290,50" fill="var(--accent)" opacity=".85" />
      <rect x="140" y="86" width="40" height="52" fill="var(--accent)" opacity=".6" />
    </svg>
  );
}

type View = { status: 'loading' } | { status: 'error' } | { status: 'ready'; packages: CatalogEntry[] };

/** SCR-009 Package catalog (states: default, empty, loading, error). AC-028: grouped by collection, only open-window packages. */
export function Packages({ api = defaultPackagesApi }: { api?: PackagesApi }) {
  const [view, setView] = useState<View>({ status: 'loading' });
  const [collection, setCollection] = useState<string>('All');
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

  if (view.status === 'loading') return <LoadingState label="Package catalog: loading state" text="Loading packages..." />;

  if (view.status === 'error') {
    return (
      <section aria-label="Package catalog: error state">
        <div className="alert error" role="alert">
          <div>
            <strong>Something went wrong.</strong> We could not load the packages.{' '}
            <button className="btn small" type="button" onClick={retry}>Retry</button>
          </div>
        </div>
      </section>
    );
  }

  const shown = view.packages.filter((p) => collection === 'All' || p.collection === collection);
  const groups = COLLECTIONS.filter((c) => shown.some((p) => p.collection === c));

  return (
    <section aria-label={shown.length === 0 && view.packages.length === 0 ? 'Package catalog: empty state' : 'Package catalog: default state'}>
      <h1>Seasonal packages</h1>
      <div className="chips" role="group" aria-label="Filter by collection">
        {['All', ...COLLECTIONS].map((c) => (
          <button key={c} type="button" className="chip" aria-pressed={collection === c} onClick={() => setCollection(c)}>{c}</button>
        ))}
      </div>
      {shown.length === 0 ? (
        <div className="empty card" style={{ marginTop: '1rem' }}>
          <h2>No packages in this collection yet</h2>
          <p className="muted">Try another collection or contact us for a custom quote.</p>
          <Link className="btn" to="/specialty">Ask for a custom quote</Link>
        </div>
      ) : (
        groups.map((g) => (
          <section key={g} aria-label={`${g} collection`} style={{ marginTop: '1rem' }}>
            <h2>{g}</h2>
            <div className="grid cols-2">
              {shown.filter((p) => p.collection === g).map((p) => (
                <article key={p.id} className="card design-card" data-collection={p.collection}>
                  <PackageImage entry={p} />
                  <div className="body">
                    <span className="tag">{p.collection}</span>
                    <h3 style={{ fontSize: 'var(--fs-lg)' }}>{p.name}</h3>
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
                    </div>
                  </div>
                </article>
              ))}
            </div>
          </section>
        ))
      )}
      <p className="small muted">Only published packages inside their season window are shown.</p>
      <p className="small"><Link to="/gallery">See what each package includes in the gallery</Link></p>
    </section>
  );
}
