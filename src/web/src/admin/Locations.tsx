import { useCallback, useEffect, useId, useState, type FormEvent } from 'react';
import { Link } from 'react-router-dom';
import { STAFF_SESSION_KEY } from './StaffSignIn';

export interface LocationDto {
  id: string;
  name: string;
  timeZone: string;
  postalCodes: string[];
  defaultCapacity: number;
  active: boolean;
}

export interface LocationInput {
  name: string;
  timeZone: string;
  postalCodes: string[];
  defaultCapacity: number;
  active?: boolean;
}

export type LoadResult =
  | { kind: 'ok'; items: LocationDto[] }
  | { kind: 'forbidden' }
  | { kind: 'unauthenticated' };

export type SaveResult =
  | { kind: 'ok'; location: LocationDto }
  | { kind: 'overlap'; postalCode: string; locationName: string }
  | { kind: 'invalid'; errors: Record<string, string> }
  | { kind: 'forbidden' }
  | { kind: 'unauthenticated' };

export interface LocationsApi {
  load: () => Promise<LoadResult>;
  create: (input: LocationInput) => Promise<SaveResult>;
  update: (id: string, input: LocationInput) => Promise<SaveResult>;
}

export const ZONES: { value: string; label: string }[] = [
  { value: 'America/Chicago', label: 'Central' },
  { value: 'America/New_York', label: 'Eastern' },
  { value: 'America/Denver', label: 'Mountain' },
  { value: 'America/Phoenix', label: 'Mountain (no DST)' },
  { value: 'America/Los_Angeles', label: 'Pacific' },
];

export const zoneLabel = (tz: string) => ZONES.find((z) => z.value === tz)?.label ?? tz;

function staffToken(): string | undefined {
  for (const key of [STAFF_SESSION_KEY, 'spark.session']) {
    try {
      const t = (JSON.parse(sessionStorage.getItem(key) ?? 'null') as { accessToken?: string } | null)?.accessToken;
      if (t) return t;
    } catch {
      /* ignore malformed storage */
    }
  }
  return undefined;
}

async function call(method: string, path: string, body?: unknown) {
  const token = staffToken();
  if (!token) return { status: 401, json: null as unknown };
  const res = await fetch(path, {
    method,
    headers: { Authorization: `Bearer ${token}`, Accept: 'application/json', ...(body ? { 'Content-Type': 'application/json' } : {}) },
    body: body ? JSON.stringify(body) : undefined,
  });
  let json: unknown;
  try {
    json = await res.json();
  } catch {
    json = null;
  }
  return { status: res.status, json };
}

async function save(method: string, path: string, input: LocationInput): Promise<SaveResult> {
  const { status, json } = await call(method, path, input);
  const j = (json ?? {}) as Record<string, unknown>;
  if (status === 200 || status === 201) return { kind: 'ok', location: json as LocationDto };
  if (status === 422 && j.code === 'AREA_OVERLAP')
    return { kind: 'overlap', postalCode: String(j.postalCode ?? ''), locationName: String(j.locationName ?? '') };
  if (status === 400) return { kind: 'invalid', errors: (j.errors ?? {}) as Record<string, string> };
  if (status === 403) return { kind: 'forbidden' };
  if (status === 401) return { kind: 'unauthenticated' };
  throw new Error(`Unexpected status ${status}`);
}

export const defaultApi: LocationsApi = {
  load: async () => {
    const { status, json } = await call('GET', '/api/v1/admin/locations');
    if (status === 403) return { kind: 'forbidden' };
    if (status === 401) return { kind: 'unauthenticated' };
    const items = (json as { items?: LocationDto[] } | null)?.items;
    if (status !== 200 || !Array.isArray(items)) throw new Error(`Unexpected status ${status}`);
    return { kind: 'ok', items };
  },
  create: (input) => save('POST', '/api/v1/admin/locations', input),
  update: (id, input) => save('PUT', `/api/v1/admin/locations/${encodeURIComponent(id)}`, input),
};

type State = { kind: 'loading' } | { kind: 'error' } | LoadResult;

const zipSummary = (codes: string[]) => (codes.length > 3 ? `${codes.slice(0, 3).join(', ')}, ...` : codes.join(', '));

/** SCR-047 Locations (states: default, overlap, deactivated, empty, loading; plus error/forbidden for the network and auth). */
export function Locations({ api = defaultApi }: { api?: LocationsApi }) {
  const id = useId();
  const [state, setState] = useState<State>({ kind: 'loading' });
  const [scope, setScope] = useState('all');
  const [name, setName] = useState('');
  const [tz, setTz] = useState('America/Chicago');
  const [zips, setZips] = useState('');
  const [cap, setCap] = useState('4');
  const [saving, setSaving] = useState(false);
  const [saved, setSaved] = useState<string | null>(null);
  const [deactivated, setDeactivated] = useState<string | null>(null);
  const [overlap, setOverlap] = useState<{ postalCode: string; locationName: string } | null>(null);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [failure, setFailure] = useState<string | null>(null);

  const refresh = useCallback(() => api.load().then(setState), [api]);

  useEffect(() => {
    let cancelled = false;
    api
      .load()
      .then((r) => !cancelled && setState(r))
      .catch(() => !cancelled && setState({ kind: 'error' }));
    return () => {
      cancelled = true;
    };
  }, [api]);

  const input = (): LocationInput => ({
    name: name.trim(),
    timeZone: tz,
    postalCodes: zips.split(/[\s,;]+/).filter(Boolean),
    defaultCapacity: Number(cap),
  });

  const clearMessages = () => {
    setSaved(null);
    setDeactivated(null);
    setOverlap(null);
    setErrors({});
    setFailure(null);
  };

  const apply = async (r: SaveResult, onOk: (l: LocationDto) => void) => {
    if (r.kind === 'ok') {
      onOk(r.location);
      await refresh();
    } else if (r.kind === 'overlap') setOverlap({ postalCode: r.postalCode, locationName: r.locationName });
    else if (r.kind === 'invalid') setErrors(r.errors);
    else if (r.kind === 'forbidden') setState({ kind: 'forbidden' });
    else setState({ kind: 'unauthenticated' });
  };

  const onSubmit = async (e: FormEvent) => {
    e.preventDefault();
    clearMessages();
    setSaving(true);
    try {
      await apply(await api.create(input()), (l) => {
        setSaved(`${l.name} saved. Its ZIP codes now drive availability.`);
        setName('');
        setZips('');
      });
    } catch {
      setFailure('We could not save the location. Please try again.');
    } finally {
      setSaving(false);
    }
  };

  const deactivate = async (l: LocationDto) => {
    clearMessages();
    try {
      await apply(
        await api.update(l.id, { name: l.name, timeZone: l.timeZone, postalCodes: l.postalCodes, defaultCapacity: l.defaultCapacity, active: false }),
        (x) => setDeactivated(x.name),
      );
    } catch {
      setFailure('We could not deactivate the location. Please try again.');
    }
  };

  if (state.kind === 'loading') {
    return (
      <section data-state="loading" aria-label="Locations: loading state">
        <div role="status" aria-live="polite" aria-busy="true">
          <p className="muted">Loading locations...</p>
          <div className="skeleton" style={{ height: 28, width: '60%' }} />
          <div className="skeleton" style={{ height: 120 }} />
          <div className="skeleton" style={{ height: 18, width: '80%' }} />
          <div className="skeleton" style={{ height: 18, width: '50%' }} />
        </div>
      </section>
    );
  }

  if (state.kind === 'forbidden') {
    return (
      <section data-state="forbidden" aria-label="Locations: forbidden state">
        <div className="empty">
          <h1>Not permitted (403)</h1>
          <p className="muted">Only a Central Admin can manage locations.</p>
          <Link className="btn secondary" to="/admin/reports">Back to reports</Link>
        </div>
      </section>
    );
  }

  if (state.kind === 'unauthenticated' || state.kind === 'error') {
    return (
      <section data-state="error" aria-label="Locations: error state">
        <h1>Locations</h1>
        <div className="alert error" role="alert">
          {state.kind === 'unauthenticated'
            ? <>Sign in to manage locations. <Link to="/staff/signin">Staff sign-in</Link></>
            : 'We could not load locations. Please try again.'}
        </div>
      </section>
    );
  }

  const items = state.items;
  const visible = scope === 'all' ? items : items.filter((l) => l.id === scope);
  const hasInactive = items.some((l) => !l.active);
  const zipErrorId = `${id}-zip-e`;
  const zipError = errors.postalCodes ?? (overlap ? `ZIP ${overlap.postalCode} is already served by ${overlap.locationName}.` : undefined);

  const form = (
    <div className="card" style={{ marginTop: '1.5rem', maxWidth: 680 }}>
      <h2>Add a location</h2>
      <form onSubmit={onSubmit} noValidate>
        <div className="field">
          <label htmlFor="l-name">Name</label>
          <input id="l-name" name="l-name" type="text" value={name} onChange={(e) => setName(e.target.value)}
            aria-invalid={errors.name ? true : undefined} aria-describedby={errors.name ? `${id}-name-e` : undefined} />
          {errors.name && <span className="error-text" id={`${id}-name-e`}>{errors.name}</span>}
        </div>
        <div className="field">
          <label htmlFor="l-tz">Time zone</label>
          <select id="l-tz" name="l-tz" value={tz} onChange={(e) => setTz(e.target.value)}>
            {ZONES.map((z) => <option key={z.value} value={z.value}>{z.label}</option>)}
          </select>
        </div>
        <div className="field">
          <label htmlFor="l-zip">Service-area ZIP codes</label>
          <input id="l-zip" name="l-zip" type="text" value={zips} onChange={(e) => setZips(e.target.value)}
            aria-invalid={zipError ? true : undefined} aria-describedby={zipError ? `${id}-zip-h ${zipErrorId}` : `${id}-zip-h`} />
          <span className="hint" id={`${id}-zip-h`}>Comma separated. A ZIP can belong to only one active location.</span>
          {zipError && <span className="error-text" id={zipErrorId}>{zipError}</span>}
        </div>
        <div className="field">
          <label htmlFor="l-cap">Default capacity per day</label>
          <input id="l-cap" name="l-cap" type="number" min={0} value={cap} onChange={(e) => setCap(e.target.value)}
            aria-invalid={errors.defaultCapacity ? true : undefined} aria-describedby={errors.defaultCapacity ? `${id}-cap-e` : undefined} />
          {errors.defaultCapacity && <span className="error-text" id={`${id}-cap-e`}>{errors.defaultCapacity}</span>}
        </div>
        <button className="btn" type="submit" disabled={saving}>{saving ? 'Saving...' : 'Save location'}</button>
      </form>
    </div>
  );

  return (
    <section data-state={overlap ? 'overlap' : items.length === 0 ? 'empty' : deactivated ? 'deactivated' : 'default'} aria-label={`Locations: ${overlap ? 'overlap' : items.length === 0 ? 'empty' : deactivated ? 'deactivated' : 'default'} state`}>
      <h1>Locations</h1>
      {overlap && (
        <div className="alert error" role="alert">
          <strong>422 AREA_OVERLAP.</strong> ZIP {overlap.postalCode} already belongs to the active location <strong>{overlap.locationName}</strong>. Remove it from the new location.
        </div>
      )}
      {failure && <div className="alert error" role="alert">{failure}</div>}
      {deactivated && (
        <div className="alert warning" role="status">
          <strong>{deactivated} deactivated.</strong> New bookings in its service area are no longer available. Existing confirmed orders are unchanged.
        </div>
      )}
      {saved && <div className="alert success" role="status">{saved}</div>}

      {items.length === 0 ? (
        <div className="empty">
          <h2>No locations yet</h2>
          <p className="muted">Add a location to start taking bookings.</p>
        </div>
      ) : (
        <>
          <div className="row between card flat" style={{ marginBottom: '1rem' }}>
            <span className="small">Scope: <strong>{scope === 'all' ? 'All locations' : items.find((l) => l.id === scope)?.name}</strong> - signed in as Central Admin</span>
            <span>
              <label className="small" htmlFor="scope-sel">Location</label>{' '}
              <select id="scope-sel" style={{ width: 'auto' }} value={scope} onChange={(e) => setScope(e.target.value)}>
                <option value="all">All locations</option>
                {items.map((l) => <option key={l.id} value={l.id}>{l.name}</option>)}
              </select>
            </span>
          </div>
          <div className="table-wrap" role="region" aria-label="Locations" tabIndex={0}>
            <table>
              <caption>Locations</caption>
              <thead>
                <tr>
                  <th scope="col">Name</th>
                  <th scope="col">Time zone</th>
                  <th scope="col">Service-area ZIPs</th>
                  <th scope="col" className="num">Default capacity / day</th>
                  <th scope="col">Status</th>
                  <th scope="col"><span className="visually-hidden">Actions</span></th>
                </tr>
              </thead>
              <tbody>
                {visible.map((l) => (
                  <tr key={l.id}>
                    <td>{l.name}</td>
                    <td>{zoneLabel(l.timeZone)}</td>
                    <td>{zipSummary(l.postalCodes)}</td>
                    <td className="num">{l.defaultCapacity} visits</td>
                    <td><span className={`tag ${l.active ? 'success' : 'danger'}`}>{l.active ? 'Active' : 'Inactive'}</span></td>
                    <td>
                      {l.active && (
                        <button type="button" className="btn secondary" onClick={() => deactivate(l)}>
                          Deactivate <span className="visually-hidden">{l.name}</span>
                        </button>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          {hasInactive && <p className="muted small">Inactive locations are not serviceable for new bookings; their confirmed orders are unchanged.</p>}
          <p className="small" style={{ marginTop: '1rem' }}>Next: <Link to="/admin/capacity">Capacity and service areas</Link></p>
        </>
      )}
      {form}
    </section>
  );
}
