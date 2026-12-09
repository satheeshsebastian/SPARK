import { useEffect, useState, type FormEvent } from 'react';
import { Link, useNavigate } from 'react-router-dom';

export type StaffSignInResult =
  | { status: 'ok'; accessToken: string; roles: string[]; locationIds: string[] }
  | { status: 'invalid' }
  | { status: 'forbidden' };

export const STAFF_SESSION_KEY = 'spark.staff.session';
const CUSTOMER_SESSION_KEY = 'spark.session';
export const STAFF_HOME_PATH = '/admin/reports';

export async function staffSignInRequest(email: string, password: string): Promise<StaffSignInResult> {
  const res = await fetch('/api/v1/staff/auth/signin', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ email: email.trim(), password }),
  });
  if (res.status === 200) {
    const b = (await res.json()) as { accessToken: string; roles: string[]; locationIds: string[] };
    return { status: 'ok', accessToken: b.accessToken, roles: b.roles, locationIds: b.locationIds };
  }
  if (res.status === 403) return { status: 'forbidden' };
  if (res.status === 401) return { status: 'invalid' };
  throw new Error('Staff sign-in failed');
}

/** If a customer session is already open in this browser, ask the API whether it may open staff pages (AC-005). */
export async function probeCustomerSession(): Promise<'forbidden' | 'none'> {
  const raw = sessionStorage.getItem(CUSTOMER_SESSION_KEY);
  if (!raw) return 'none';
  try {
    const { accessToken } = JSON.parse(raw) as { accessToken?: string };
    if (!accessToken) return 'none';
    const res = await fetch('/api/v1/staff/me', { headers: { Authorization: `Bearer ${accessToken}` } });
    return res.status === 403 ? 'forbidden' : 'none';
  } catch {
    return 'none';
  }
}

type State = 'default' | 'error' | 'forbidden' | 'loading';

/** SCR-037 Staff sign-in (states: default, error, forbidden). Customer accounts cannot sign in here. */
export function StaffSignIn({
  submit = staffSignInRequest,
  probe = probeCustomerSession,
}: {
  submit?: (email: string, password: string) => Promise<StaffSignInResult>;
  probe?: () => Promise<'forbidden' | 'none'>;
}) {
  const navigate = useNavigate();
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [state, setState] = useState<State>('default');

  useEffect(() => {
    let cancelled = false;
    probe()
      .then((r) => !cancelled && r === 'forbidden' && setState('forbidden'))
      .catch(() => undefined);
    return () => {
      cancelled = true;
    };
  }, [probe]);

  async function onSubmit(e: FormEvent) {
    e.preventDefault();
    setState('loading');
    try {
      const r = await submit(email, password);
      if (r.status === 'ok') {
        sessionStorage.setItem(
          STAFF_SESSION_KEY,
          JSON.stringify({ accessToken: r.accessToken, roles: r.roles, locationIds: r.locationIds }),
        );
        navigate(STAFF_HOME_PATH);
        return;
      }
      setPassword('');
      setState(r.status === 'forbidden' ? 'forbidden' : 'error');
    } catch {
      setPassword('');
      setState('error');
    }
  }

  if (state === 'loading') {
    return (
      <section data-state="loading" aria-label="Staff sign-in: loading state">
        <div role="status" aria-live="polite" aria-busy="true">
          <p className="muted">Signing you in...</p>
          <div className="skeleton" style={{ height: 28, width: '60%' }} />
          <div className="skeleton" style={{ height: 120 }} />
        </div>
      </section>
    );
  }

  if (state === 'forbidden') {
    return (
      <section data-state="forbidden" aria-label="Staff sign-in: forbidden state">
        <div className="card accent" style={{ maxWidth: 480, margin: '2rem auto' }}>
          <h1>SPARK staff sign-in</h1>
          <div className="alert error" role="alert">
            This account is a customer account and cannot open staff pages (403). <Link to="/signin">Customer sign-in</Link>
          </div>
        </div>
      </section>
    );
  }

  const isError = state === 'error';
  return (
    <section data-state={isError ? 'error' : 'default'} aria-label={isError ? 'Staff sign-in: error state' : 'Staff sign-in: default state'}>
      <div className="card accent" style={{ maxWidth: 480, margin: '2rem auto' }}>
        <h1>SPARK staff sign-in</h1>
        {isError ? (
          <div className="alert error" role="alert">Sign-in failed. Check your email and password.</div>
        ) : (
          <p className="muted small">
            For crew managers, location admins and central admins. Customer accounts cannot sign in here.
          </p>
        )}
        <form onSubmit={onSubmit}>
          <div className="field">
            <label htmlFor="st-em">Work email <span aria-hidden="true">*</span><span className="visually-hidden">(required)</span></label>
            <input id="st-em" name="st-em" type="email" value={email} autoComplete="username" required
              onChange={(e) => setEmail(e.target.value)} />
          </div>
          <div className="field">
            <label htmlFor="st-pw">Password <span aria-hidden="true">*</span><span className="visually-hidden">(required)</span></label>
            <input id="st-pw" name="st-pw" type="password" value={password} autoComplete="current-password" required
              onChange={(e) => setPassword(e.target.value)} />
          </div>
          <button className="btn" type="submit">Sign in</button>
        </form>
      </div>
    </section>
  );
}
