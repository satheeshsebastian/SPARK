import { useEffect, useMemo, useRef, useState } from 'react';
import { Link } from 'react-router-dom';
import { Field } from '../components/Field';
import { COLLECTIONS, PackageImage, defaultPackagesApi, type CatalogEntry, type CatalogFilters, type PackagesApi } from './Packages';
import { LoadingState } from './Profile';

type Part = 'All' | 'Interior' | 'Exterior';
type View = { status: 'loading' } | { status: 'error' } | { status: 'ready' };

const unique = (xs: string[]) => [...new Set(xs)].sort((a, b) => a.localeCompare(b));

/** SCR-010 Gallery (states: default, empty, loading). AC-029: filter by season, room type, exterior area and style with a result count. */
export function Gallery({ api = defaultPackagesApi }: { api?: PackagesApi }) {
  const [view, setView] = useState<View>({ status: 'loading' });
  const [all, setAll] = useState<CatalogEntry[]>([]);
  const [shown, setShown] = useState<CatalogEntry[]>([]);
  const [filters, setFilters] = useState<CatalogFilters>({});
  const [part, setPart] = useState<Part>('All');
  const [attempt, setAttempt] = useState(0);
  const [filtering, setFiltering] = useState(false);
  const seq = useRef(0);

  useEffect(() => {
    let cancelled = false;
    api.list().then(
      (r) => {
        if (cancelled) return;
        setAll(r.packages);
        setShown(r.packages);
        setFilters({});
        setView({ status: 'ready' });
      },
      () => !cancelled && setView({ status: 'error' }),
    );
    return () => {
      cancelled = true;
    };
  }, [api, attempt]);

  const apply = (next: CatalogFilters) => {
    setFilters(next);
    setFiltering(true);
    const mine = ++seq.current;
    api.list(next).then(
      (r) => {
        if (mine !== seq.current) return; // a newer filter change superseded this response
        setShown(r.packages);
        setFiltering(false);
      },
      () => {
        if (mine !== seq.current) return;
        setFiltering(false);
        setView({ status: 'error' });
      },
    );
  };

  const options = useMemo(
    () => ({
      rooms: unique(all.flatMap((p) => p.roomTypes)),
      areas: unique(all.flatMap((p) => p.exteriorAreas)),
    }),
    [all],
  );

  if (view.status === 'loading') return <LoadingState label="Gallery: loading state" text="Loading gallery..." />;

  if (view.status === 'error') {
    return (
      <section aria-label="Gallery: error state">
        <div className="alert error" role="alert">
          <div>
            <strong>Something went wrong.</strong> We could not load the gallery.{' '}
            <button className="btn small" type="button" onClick={() => { setView({ status: 'loading' }); setAttempt((n) => n + 1); }}>Retry</button>
          </div>
        </div>
      </section>
    );
  }

  const cards = shown.flatMap((p) => {
    const out: { key: string; entry: CatalogEntry; part: 'Interior' | 'Exterior' }[] = [];
    if (part !== 'Exterior' && p.roomTypes.length > 0) out.push({ key: `${p.id}-i`, entry: p, part: 'Interior' });
    if (part !== 'Interior' && p.exteriorAreas.length > 0) out.push({ key: `${p.id}-e`, entry: p, part: 'Exterior' });
    return out;
  });
  const hasFilter = Object.values(filters).some(Boolean);
  const clear = () => {
    setPart('All');
    apply({});
  };

  return (
    <section aria-label={cards.length === 0 ? 'Gallery: empty state' : 'Gallery: default state'}>
      <h1>Gallery: see what each package includes</h1>
      <form className="card" aria-label="Filter gallery" onSubmit={(e) => e.preventDefault()}>
        <div className="grid cols-2">
          <Field
            id="g-season"
            label="Season"
            render={(aria) => (
              <select {...aria} value={filters.season ?? ''} onChange={(e) => apply({ ...filters, season: e.target.value })}>
                <option value="">All seasons</option>
                {COLLECTIONS.map((c) => <option key={c} value={c}>{c}</option>)}
              </select>
            )}
          />
          <Field
            id="g-room"
            label="Room type"
            render={(aria) => (
              <select {...aria} value={filters.roomType ?? ''} onChange={(e) => apply({ ...filters, roomType: e.target.value })}>
                <option value="">All room types</option>
                {options.rooms.map((r) => <option key={r} value={r}>{r}</option>)}
              </select>
            )}
          />
          <Field
            id="g-area"
            label="Exterior area"
            render={(aria) => (
              <select {...aria} value={filters.exteriorArea ?? ''} onChange={(e) => apply({ ...filters, exteriorArea: e.target.value })}>
                <option value="">All exterior areas</option>
                {options.areas.map((r) => <option key={r} value={r}>{r}</option>)}
              </select>
            )}
          />
          <Field
            id="g-style"
            label="Style"
            render={(aria) => (
              <input {...aria} type="search" maxLength={100} value={filters.style ?? ''} onChange={(e) => apply({ ...filters, style: e.target.value })} />
            )}
          />
        </div>
      </form>
      <div className="chips" role="group" aria-label="Show part" style={{ marginTop: '1rem' }}>
        {(['All', 'Interior', 'Exterior'] as Part[]).map((p) => (
          <button key={p} type="button" className="chip" aria-pressed={part === p} onClick={() => setPart(p)}>{p}</button>
        ))}
      </div>
      <p role="status" aria-live="polite" className="small" style={{ marginTop: '.5rem' }}>
        {filtering ? 'Updating results...' : `${shown.length} ${shown.length === 1 ? 'package matches' : 'packages match'}`}
      </p>
      {cards.length === 0 ? (
        <div className="empty card">
          <h2>Nothing matches this filter</h2>
          <p className="muted">Clear the filter to see every package.</p>
          <button className="btn" type="button" onClick={clear} disabled={!hasFilter && part === 'All'}>Clear filter</button>
        </div>
      ) : (
        <div className="grid cols-3" style={{ marginTop: '1rem' }}>
          {cards.map(({ key, entry, part: kind }) => (
            <figure key={key} className="card design-card">
              <PackageImage entry={entry} part={kind.toLowerCase()} />
              <figcaption className="body">
                <strong>{entry.name}: {kind}</strong>
                <span className="small muted">{(kind === 'Interior' ? entry.roomTypes : entry.exteriorAreas).join(', ')}</span>
                <span className="small">Includes: {(kind === 'Interior' ? entry.interiorItems : entry.exteriorItems).join(', ') || 'see package'}</span>
                <Link className="btn small secondary" to={`/packages/${entry.id}`} aria-label={`Full contents and quantities of ${entry.name}`}>
                  Full contents and quantities
                </Link>
              </figcaption>
            </figure>
          ))}
        </div>
      )}
      <p className="small"><Link to="/packages">Package catalog</Link></p>
    </section>
  );
}
