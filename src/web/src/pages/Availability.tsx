import { useCallback, useEffect, useState } from 'react';
import { Link, Navigate, useSearchParams } from 'react-router-dom';
import { Field } from '../components/Field';
import { Home, defaultApi as homesApi, getSelectedHomeId, selectHome } from './Homes';
import { LoadingState, UnauthorizedError, authHeaders, sessionCredential } from './Profile';

export interface HomeAvailability {
  serviceable: boolean;
  locationId: string | null;
  locationName: string | null;
  timeZone: string | null;
  /** ISO date (yyyy-MM-dd) of the first bookable date at the serving location. */
  nextBookableDate: string | null;
  /** AC-056: false means package lines for this home cannot be checked out. */
  canCheckout: boolean;
}

export interface AvailabilityApi {
  listHomes: () => Promise<Home[]>;
  check: (homeId: string) => Promise<HomeAvailability | null>;
}

export const defaultAvailabilityApi: AvailabilityApi = {
  listHomes: () => homesApi.list(),
  async check(homeId) {
    const res = await fetch(`/api/v1/me/homes/${encodeURIComponent(homeId)}/availability`, { headers: authHeaders() });
    if (res.status === 401) throw new UnauthorizedError();
    if (res.status === 404) return null;
    if (!res.ok) throw new Error('Could not check availability');
    return ((await res.json()) as { availability: HomeAvailability }).availability;
  },
};

const ZONE_LABELS: Record<string, string> = {
  'America/New_York': 'Eastern',
  'America/Chicago': 'Central',
  'America/Denver': 'Mountain',
  'America/Phoenix': 'Mountain (no daylight saving)',
  'America/Los_Angeles': 'Pacific',
};

export function formatBookableDate(iso: string): string {
  const [y, m, d] = iso.split('-').map(Number);
  return new Date(Date.UTC(y, m - 1, d)).toLocaleDateString('en-US', { weekday: 'short', month: 'short', day: 'numeric', year: 'numeric', timeZone: 'UTC' });
}

const homeLabel = (h: Home) => `${h.nickname ?? h.street} - ${h.city}, ${h.state} ${h.zip}`;

type View = 'loading' | 'ready' | 'error';
type Result = { status: 'idle' } | { status: 'checking' } | { status: 'done'; availability: HomeAvailability } | { status: 'failed' };

/** SCR-008 Service availability check (states: default, unavailable, loading, error). AC-055, AC-056. */
export function Availability({ api = defaultAvailabilityApi }: { api?: AvailabilityApi }) {
  const [params] = useSearchParams();
  const [signedOut, setSignedOut] = useState(sessionCredential() === null);
  const [view, setView] = useState<View>('loading');
  const [homes, setHomes] = useState<Home[]>([]);
  const [homeId, setHomeId] = useState<string>('');
  const [result, setResult] = useState<Result>({ status: 'idle' });
  const [attempt, setAttempt] = useState(0);

  const fail = useCallback((e: unknown, fallback: () => void) => {
    if (e instanceof UnauthorizedError) setSignedOut(true);
    else fallback();
  }, []);

  const check = useCallback(
    async (id: string) => {
      setResult({ status: 'checking' });
      try {
        const a = await api.check(id);
        if (a === null) setResult({ status: 'failed' });
        else setResult({ status: 'done', availability: a });
      } catch (e) {
        fail(e, () => setResult({ status: 'failed' }));
      }
    },
    [api, fail],
  );

  useEffect(() => {
    if (signedOut) return;
    let cancelled = false;
    api.listHomes().then(
      (list) => {
        if (cancelled) return;
        setHomes(list);
        setView('ready');
        const wanted = params.get('homeId') ?? getSelectedHomeId();
        const initial = list.find((h) => h.id === wanted) ?? list[0];
        if (initial) {
          setHomeId(initial.id);
          void check(initial.id);
        }
      },
      (e: unknown) => {
        if (!cancelled) fail(e, () => setView('error'));
      },
    );
    return () => {
      cancelled = true;
    };
    // The initial homeId comes from the URL once per load; later changes are user-driven.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [api, signedOut, attempt]);

  if (signedOut) return <Navigate to="/signin" replace />;
  if (view === 'loading') return <LoadingState label="Service availability check: loading state" text="Loading availability..." />;

  if (view === 'error' || result.status === 'failed') {
    return (
      <section aria-label="Service availability check: error state">
        <div className="alert error" role="alert">
          <div>
            <strong>Something went wrong.</strong> Availability could not be checked right now.
            <p style={{ margin: '.5rem 0 0' }}>
              <button
                type="button"
                className="btn small secondary"
                onClick={() => {
                  if (view === 'error') {
                    setView('loading');
                    setAttempt((n) => n + 1);
                  } else if (homeId) void check(homeId);
                }}
              >
                Try again
              </button>
            </p>
          </div>
        </div>
      </section>
    );
  }

  const selectedHome = homes.find((h) => h.id === homeId);

  if (result.status === 'done' && !result.availability.serviceable && selectedHome) {
    return (
      <section aria-label="Service availability check: unavailable state">
        <h1>Is my home serviceable?</h1>
        <div className="card" style={{ maxWidth: 640 }}>
          <p>
            <strong>{`${selectedHome.street}, ${selectedHome.city}, ${selectedHome.state} ${selectedHome.zip}`}</strong>
          </p>
          <div className="alert warning" role="status">
            We do not serve this address yet. You cannot check out items for this home, but you can browse packages and join the waitlist.
          </div>
          <div className="row">
            <button type="button" className="btn secondary" onClick={() => setResult({ status: 'idle' })}>Choose a different home</button>
            <Link className="btn secondary" to="/packages">Browse packages</Link>
          </div>
        </div>
      </section>
    );
  }

  const a = result.status === 'done' ? result.availability : null;

  return (
    <section aria-label="Service availability check: default state">
      <h1>Is my home serviceable?</h1>
      {homes.length === 0 ? (
        <div className="card" style={{ maxWidth: 640 }}>
          <p className="muted">Add a home so we can check service availability.</p>
          <Link className="btn" to="/account/homes">Add a home</Link>
        </div>
      ) : (
        <form
          className="card"
          style={{ maxWidth: 640 }}
          onSubmit={(e) => {
            e.preventDefault();
            if (homeId) {
              selectHome(homeId);
              void check(homeId);
            }
          }}
        >
          <Field
            id="home"
            label="Home"
            render={(aria) => (
              <select {...aria} name="home" value={homeId} onChange={(e) => { setHomeId(e.target.value); setResult({ status: 'idle' }); }}>
                {homes.map((h) => (
                  <option key={h.id} value={h.id}>{homeLabel(h)}</option>
                ))}
              </select>
            )}
          />
          <button type="submit" className="btn" disabled={result.status === 'checking'}>Check availability</button>
        </form>
      )}
      <div aria-live="polite">
        {result.status === 'checking' && <p className="muted" role="status">Loading availability...</p>}
        {a?.serviceable && (
          <div className="card accent" style={{ maxWidth: 640, marginTop: '1rem' }}>
            <h2>
              Serviceable <span className="tag success">Available</span>
            </h2>
            <p>
              Your home is served by the <strong>{a.locationName}</strong> crew
              {a.timeZone && ZONE_LABELS[a.timeZone] ? ` (time zone: ${ZONE_LABELS[a.timeZone]})` : ''}.
            </p>
            <p>
              Next bookable date: <strong>{a.nextBookableDate ? formatBookableDate(a.nextBookableDate) : 'No dates are open right now'}</strong>
            </p>
            <Link className="btn" to="/plan-builder">Start a plan for this home</Link>
          </div>
        )}
      </div>
    </section>
  );
}
