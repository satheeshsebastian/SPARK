import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { STAFF_SESSION_KEY } from './StaffSignIn';

export interface PermissionRowDto {
  permission: string;
  crewManager: boolean;
  locationAdmin: boolean;
  centralAdmin: boolean;
}

export type RolesResult =
  | { kind: 'ok'; rows: PermissionRowDto[] }
  | { kind: 'forbidden' }
  | { kind: 'unauthenticated' };

export type RolesLoader = () => Promise<RolesResult>;

/** GET /api/v1/staff/roles with the staff token. 403 = not a Central Admin (or a customer token); 401 = not signed in. */
export const loadRoles: RolesLoader = async () => {
  let token: string | undefined;
  try {
    token = (JSON.parse(sessionStorage.getItem(STAFF_SESSION_KEY) ?? 'null') as { accessToken?: string } | null)?.accessToken;
  } catch {
    token = undefined;
  }
  if (!token) {
    // No staff token: send whatever customer token exists so the server decides (403 for a customer).
    try {
      token = (JSON.parse(sessionStorage.getItem('spark.session') ?? 'null') as { accessToken?: string } | null)?.accessToken;
    } catch {
      token = undefined;
    }
  }
  if (!token) return { kind: 'unauthenticated' };
  const res = await fetch('/api/v1/staff/roles', { headers: { Authorization: `Bearer ${token}`, Accept: 'application/json' } });
  if (res.status === 403) return { kind: 'forbidden' };
  if (res.status === 401) return { kind: 'unauthenticated' };
  if (res.status !== 200) throw new Error(`Unexpected status ${res.status}`);
  const body = (await res.json()) as { rows?: PermissionRowDto[] };
  if (!Array.isArray(body.rows)) throw new Error('Invalid roles body');
  return { kind: 'ok', rows: body.rows };
};

type State = { kind: 'loading' } | { kind: 'error' } | RolesResult;

function Cell({ allowed }: { allowed: boolean }) {
  return allowed ? <span aria-label="Allowed">Yes</span> : <span aria-label="Denied" className="muted">No</span>;
}

/** SCR-061 Roles and permissions (states: default, forbidden; plus loading and error for the network). */
export function Roles({ loader = loadRoles }: { loader?: RolesLoader }) {
  const [state, setState] = useState<State>({ kind: 'loading' });

  useEffect(() => {
    let cancelled = false;
    loader()
      .then((r) => !cancelled && setState(r))
      .catch(() => !cancelled && setState({ kind: 'error' }));
    return () => {
      cancelled = true;
    };
  }, [loader]);

  if (state.kind === 'loading') {
    return (
      <section data-state="loading" aria-label="Roles and permissions: loading state">
        <div role="status" aria-live="polite" aria-busy="true">
          <p className="muted">Loading permissions...</p>
          <div className="skeleton" style={{ height: 28, width: '60%' }} />
          <div className="skeleton" style={{ height: 160 }} />
        </div>
      </section>
    );
  }

  if (state.kind === 'forbidden') {
    return (
      <section data-state="forbidden" aria-label="Roles and permissions: forbidden state">
        <div className="empty">
          <h1>Not permitted (403)</h1>
          <p className="muted">Only a Central Admin can edit the permission matrix.</p>
          <Link className="btn secondary" to="/admin/reports">Back to reports</Link>
        </div>
      </section>
    );
  }

  if (state.kind === 'unauthenticated' || state.kind === 'error') {
    return (
      <section data-state="error" aria-label="Roles and permissions: error state">
        <h1>Roles and permissions</h1>
        <div className="alert error" role="alert">
          {state.kind === 'unauthenticated'
            ? <>Sign in to view roles and permissions. <Link to="/staff/signin">Staff sign-in</Link></>
            : 'We could not load the permission matrix. Please try again.'}
        </div>
      </section>
    );
  }

  return (
    <section data-state="default" aria-label="Roles and permissions: default state">
      <h1>Roles and permissions</h1>
      <div className="row between card flat" style={{ marginBottom: '1rem' }}>
        <span className="small">Scope: <strong>All locations</strong> - signed in as Central Admin</span>
        <span>
          <label className="small" htmlFor="scope-sel">Location</label>{' '}
          <select id="scope-sel" style={{ width: 'auto' }}>
            <option>All locations</option>
          </select>
        </span>
      </div>
      <div className="table-wrap" role="region" aria-label="Permission matrix" tabIndex={0}>
        <table>
          <caption>Permission matrix</caption>
          <thead>
            <tr>
              <th scope="col">Permission</th>
              <th scope="col">Crew Manager</th>
              <th scope="col">Location Admin</th>
              <th scope="col">Central Admin</th>
            </tr>
          </thead>
          <tbody>
            {state.rows.map((r) => (
              <tr key={r.permission}>
                <td>{r.permission}</td>
                <td><Cell allowed={r.crewManager} /></td>
                <td><Cell allowed={r.locationAdmin} /></td>
                <td><Cell allowed={r.centralAdmin} /></td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <p className="muted small">Refund role set is configurable (open decision O-17). Customer accounts have no staff permissions.</p>
    </section>
  );
}
