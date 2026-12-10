import { useState, type FormEvent } from 'react';
import { Field } from '../components/Field';
import { call, staffSession, type Result } from './operationsApi';
import { stateShell, usePage } from './operationsShell';

export interface LocationRef {
  id: string;
  name: string;
}

export interface StaffAccountDto {
  id: string;
  name: string;
  email: string;
  role: string;
  roleLabel: string;
  active: boolean;
  locations: LocationRef[];
  canDeactivate: boolean;
}

export interface StaffListDto {
  scope: LocationRef[];
  items: StaffAccountDto[];
}

export interface CreatedStaffDto {
  account: StaffAccountDto;
  temporaryPassword: string;
  audited: boolean;
}

export interface CreateStaffInput {
  name: string;
  email: string;
  role: string;
  locationId?: string;
}

export interface StaffMgmtApi {
  list: () => Promise<Result<StaffListDto>>;
  create: (input: CreateStaffInput) => Promise<Result<CreatedStaffDto>>;
  deactivate: (id: string) => Promise<Result<{ account: StaffAccountDto; audited: boolean }>>;
}

export const defaultApi: StaffMgmtApi = {
  list: () => call('GET', '/api/v1/staff/accounts'),
  create: (input) => call('POST', '/api/v1/staff/accounts', input),
  deactivate: (id) => call('POST', `/api/v1/staff/accounts/${encodeURIComponent(id)}/deactivate`),
};

const CREW = 'LOCATION_CREW_MANAGER';
const FORBIDDEN_TEXT = 'A Location Admin cannot create a Central Admin or staff for another location (403).';

const roleName = (codes?: string[]) => (codes?.includes('CENTRAL_ADMIN') ? 'Central Admin' : codes?.includes('LOCATION_ADMIN') ? 'Location Admin' : 'staff');

/** SCR-049 Location staff (states: default, error; loading, forbidden and empty list come from the shared shells). */
export function StaffMgmt({ api = defaultApi }: { api?: StaffMgmtApi }) {
  const [state, reload] = usePage(() => api.list(), 'staff');
  const [name, setName] = useState('');
  const [email, setEmail] = useState('');
  const [locationId, setLocationId] = useState('');
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [notice, setNotice] = useState<{ text: string; password?: string } | null>(null);
  const [failure, setFailure] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const shell = stateShell(state, 'Location staff', 'Loading staff...');
  if (shell) return shell;
  if (state.kind !== 'ok') return null;
  const { scope, items } = state.value;
  const chosenLocation = scope.length === 1 ? scope[0].id : locationId;

  const clear = () => {
    setErrors({});
    setNotice(null);
    setFailure(null);
  };

  const onFailure = (kind: string) =>
    setFailure(kind === 'forbidden' ? FORBIDDEN_TEXT : kind === 'unauthenticated' ? 'Sign in to continue.' : 'We could not complete that. Please try again.');

  const add = async (e: FormEvent) => {
    e.preventDefault();
    clear();
    const next: Record<string, string> = {};
    if (!name.trim()) next.name = 'Enter a name.';
    if (!email.trim()) next.email = 'Enter a work email.';
    if (!chosenLocation) next.locationId = 'Choose a location.';
    if (Object.keys(next).length > 0) {
      setErrors(next);
      return;
    }
    setBusy(true);
    try {
      const r = await api.create({ name: name.trim(), email: email.trim(), role: CREW, locationId: chosenLocation });
      if (r.kind === 'ok') {
        setNotice({ text: `${r.value.account.name} added and audited.`, password: r.value.temporaryPassword });
        setName('');
        setEmail('');
        await reload();
      } else if (r.kind === 'invalid') setErrors(r.errors);
      else onFailure(r.kind);
    } catch {
      onFailure('error');
    } finally {
      setBusy(false);
    }
  };

  const deactivate = async (a: StaffAccountDto) => {
    clear();
    try {
      const r = await api.deactivate(a.id);
      if (r.kind === 'ok') {
        setNotice({ text: `${a.name} deactivated and audited.` });
        await reload();
      } else onFailure(r.kind);
    } catch {
      onFailure('error');
    }
  };

  const scopeNames = scope.map((l) => l.name).join(', ') || 'No location';

  return (
    <section data-state={failure ? 'error' : 'default'} aria-label={`Location staff: ${failure ? 'error' : 'default'} state`}>
      <h1>Location staff</h1>
      <div className="row between card flat" style={{ marginBottom: '1rem' }}>
        <span className="small">Scope: <strong>{scopeNames}</strong> - signed in as {roleName(staffSession().roles)}</span>
        <span className="tag">Location-scoped</span>
      </div>
      {failure && <div className="alert error" role="alert">{failure}</div>}
      {notice && (
        <div className="alert success" role="status">
          {notice.text}
          {notice.password && (
            <>
              {' '}Temporary password (shown once, share it securely): <code>{notice.password}</code>
            </>
          )}
        </div>
      )}

      <div className="table-wrap" role="region" aria-label={`Staff at ${scopeNames}`} tabIndex={0}>
        <table>
          <caption>Staff at {scopeNames}</caption>
          <thead>
            <tr>
              <th scope="col">Name</th>
              <th scope="col">Role</th>
              <th scope="col">Status</th>
              <th scope="col"><span className="visually-hidden">Actions</span></th>
            </tr>
          </thead>
          <tbody>
            {items.length === 0 && (
              <tr><td colSpan={4} className="muted">No staff yet. Add a crew manager below.</td></tr>
            )}
            {items.map((a) => (
              <tr key={a.id}>
                <td>{a.name}</td>
                <td>{a.roleLabel}</td>
                <td><span className={`tag ${a.active ? 'success' : 'danger'}`}>{a.active ? 'Active' : 'Inactive'}</span></td>
                <td>
                  {a.canDeactivate ? (
                    <button type="button" className="btn small secondary" onClick={() => deactivate(a)}>
                      Deactivate <span className="visually-hidden">{a.name}</span>
                    </button>
                  ) : '-'}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      <form className="card" style={{ marginTop: '1rem', maxWidth: 520 }} onSubmit={add} noValidate>
        <h2>Add crew manager</h2>
        <Field id="sm-n" name="sm-n" label="Name" type="text" value={name} onChange={(e) => setName(e.target.value)} error={errors.name} />
        <Field id="sm-e" name="sm-e" label="Work email" type="email" value={email} onChange={(e) => setEmail(e.target.value)} error={errors.email} />
        {scope.length > 1 && (
          <Field id="sm-l" label="Location" error={errors.locationId}
            render={(aria) => (
              <select {...aria} name="sm-l" value={locationId} onChange={(e) => setLocationId(e.target.value)}>
                <option value="">Choose a location</option>
                {scope.map((l) => <option key={l.id} value={l.id}>{l.name}</option>)}
              </select>
            )} />
        )}
        <Field id="sm-r" label="Role" hint="Location Admins can add Crew Managers for their own location only."
          render={(aria) => (
            <select {...aria} name="sm-r" defaultValue={CREW}>
              <option value={CREW}>Location Crew Manager</option>
            </select>
          )} />
        {errors.locationId && scope.length <= 1 && <span className="error-text" role="alert">{errors.locationId}</span>}
        <button className="btn" type="submit" disabled={busy}>Add</button>
      </form>
    </section>
  );
}
