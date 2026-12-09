import { useState, type FormEvent } from 'react';
import { Link, useNavigate } from 'react-router-dom';

export type SignInResult =
  | { status: 'ok'; accessToken: string; refreshToken: string }
  | { status: 'invalid' }
  | { status: 'throttled' };

export async function signInRequest(email: string, password: string): Promise<SignInResult> {
  const res = await fetch('/api/v1/auth/signin', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ email: email.trim(), password }),
  });
  if (res.status === 200) {
    const b = (await res.json()) as { accessToken: string; refreshToken: string };
    return { status: 'ok', accessToken: b.accessToken, refreshToken: b.refreshToken };
  }
  if (res.status === 429) return { status: 'throttled' };
  if (res.status === 401) return { status: 'invalid' };
  throw new Error('Sign-in failed');
}

export const SESSION_KEY = 'spark.session';
export const HOME_PATH = '/home';

/** SCR-003 Sign in (states: default, error, locked, loading). Lands on the personalized home (SCR-004) on success. */
export function SignIn({ submit = signInRequest }: { submit?: (email: string, password: string) => Promise<SignInResult> }) {
  const navigate = useNavigate();
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [state, setState] = useState<'default' | 'error' | 'locked' | 'loading'>('default');
  const [message, setMessage] = useState('Email or password is incorrect.');

  async function onSubmit(e: FormEvent) {
    e.preventDefault();
    setState('loading');
    try {
      const r = await submit(email, password);
      if (r.status === 'ok') {
        sessionStorage.setItem(SESSION_KEY, JSON.stringify({ accessToken: r.accessToken, refreshToken: r.refreshToken }));
        navigate(HOME_PATH);
        return;
      }
      setPassword('');
      if (r.status === 'throttled') setState('locked');
      else {
        setMessage('Email or password is incorrect.');
        setState('error');
      }
    } catch {
      setPassword('');
      setMessage('We could not sign you in right now. Please try again.');
      setState('error');
    }
  }

  if (state === 'loading') {
    return (
      <section aria-label="Sign in: loading state">
        <div role="status" aria-live="polite" aria-busy="true">
          <p className="muted">Loading your account...</p>
          <div className="skeleton" style={{ height: 28, width: '60%' }} />
          <div className="skeleton" style={{ height: 120 }} />
          <div className="skeleton" style={{ height: 18, width: '80%' }} />
          <div className="skeleton" style={{ height: 18, width: '50%' }} />
        </div>
      </section>
    );
  }

  if (state === 'locked') {
    return (
      <section aria-label="Sign in: locked state">
        <div className="card accent" style={{ maxWidth: 480, margin: 'auto' }}>
          <h1>Welcome back</h1>
          <div className="alert warning" role="status">
            Too many attempts. Please wait 15 minutes or reset your password.
          </div>
          <button className="btn" type="button" disabled aria-disabled="true">Sign in</button>
        </div>
      </section>
    );
  }

  const isError = state === 'error';
  return (
    <section aria-label={isError ? 'Sign in: error state' : 'Sign in: default state'}>
      <div className="card accent" style={{ maxWidth: 480, margin: 'auto' }}>
        <h1>Welcome back</h1>
        {isError && <div className="alert error" role="alert">{message}</div>}
        <form onSubmit={onSubmit}>
          <div className="field">
            <label htmlFor="si-em">Email <span aria-hidden="true">*</span><span className="visually-hidden">(required)</span></label>
            <input id="si-em" name="si-em" type="email" value={email} autoComplete="username" required
              onChange={(e) => setEmail(e.target.value)} />
          </div>
          <div className="field">
            <label htmlFor="si-pw">Password <span aria-hidden="true">*</span><span className="visually-hidden">(required)</span></label>
            <input id="si-pw" name="si-pw" type="password" value={password} autoComplete="current-password" required
              onChange={(e) => setPassword(e.target.value)}
              aria-invalid={isError ? true : undefined} aria-describedby={isError ? 'si-pw-e' : undefined} />
            {isError && <span className="error-text" id="si-pw-e">Check your password and try again.</span>}
          </div>
          <button className="btn" type="submit">Sign in</button>
        </form>
        <p className="small"><Link to="/register">Create an account</Link> - <Link to="/signin">Forgot password?</Link></p>
      </div>
    </section>
  );
}
