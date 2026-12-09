import { useEffect, useRef, useState, type FormEvent } from 'react';
import { Link, Navigate } from 'react-router-dom';
import { Field } from '../components/Field';

export interface ProfileData {
  name: string;
  email: string;
  phone: string | null;
}

export type SaveResult = { status: 'ok'; profile: ProfileData } | { status: 'invalid'; fields: Record<string, string> };

export class UnauthorizedError extends Error {}

const SESSION_KEY = 'spark.session';

/**
 * Customer credential for /me/*. The API verifies the signed-in session (see identity contract); today the
 * session token it can verify is the refresh token that sign-in returned.
 */
export function sessionCredential(): string | null {
  try {
    const s = JSON.parse(sessionStorage.getItem(SESSION_KEY) ?? 'null') as { refreshToken?: string } | null;
    return s?.refreshToken ?? null;
  } catch {
    return null;
  }
}

export function authHeaders(extra: Record<string, string> = {}): Record<string, string> {
  return { Accept: 'application/json', Authorization: `Bearer ${sessionCredential() ?? ''}`, ...extra };
}

export async function loadProfile(): Promise<ProfileData> {
  const res = await fetch('/api/v1/me/profile', { headers: authHeaders() });
  if (res.status === 401) throw new UnauthorizedError();
  if (!res.ok) throw new Error('Could not load profile');
  return (await res.json()) as ProfileData;
}

export async function saveProfile(p: ProfileData): Promise<SaveResult> {
  const res = await fetch('/api/v1/me/profile', {
    method: 'PUT',
    headers: authHeaders({ 'Content-Type': 'application/json' }),
    body: JSON.stringify({ name: p.name, email: p.email, phone: p.phone ?? '' }),
  });
  if (res.status === 401) throw new UnauthorizedError();
  if (res.status === 422) {
    const b = (await res.json()) as { fields?: Record<string, string> };
    return { status: 'invalid', fields: b.fields ?? {} };
  }
  if (!res.ok) throw new Error('Could not save profile');
  return { status: 'ok', profile: (await res.json()) as ProfileData };
}

export function AccountTabs({ current }: { current: 'contact' | 'homes' }) {
  return (
    <div className="chips" role="group" aria-label="Account sections">
      <Link className={current === 'contact' ? 'chip on' : 'chip'} to="/account/profile" aria-current={current === 'contact' ? 'true' : undefined}>Contact</Link>
      <Link className={current === 'homes' ? 'chip on' : 'chip'} to="/account/homes" aria-current={current === 'homes' ? 'true' : undefined}>Homes</Link>
    </div>
  );
}

export function LoadingState({ label, text }: { label: string; text: string }) {
  return (
    <section aria-label={label}>
      <div role="status" aria-live="polite" aria-busy="true">
        <p className="muted">{text}</p>
        <div className="skeleton" style={{ height: 28, width: '60%' }} />
        <div className="skeleton" style={{ height: 120 }} />
        <div className="skeleton" style={{ height: 18, width: '80%' }} />
        <div className="skeleton" style={{ height: 18, width: '50%' }} />
      </div>
    </section>
  );
}

type View = 'loading' | 'default' | 'error';

/** SCR-005 Account: contact details (states: default, loading, error). AC-007. */
export function Profile({ load = loadProfile, save = saveProfile }: {
  load?: () => Promise<ProfileData>;
  save?: (p: ProfileData) => Promise<SaveResult>;
}) {
  const [view, setView] = useState<View>('loading');
  const [saving, setSaving] = useState(false);
  const [signedOut, setSignedOut] = useState(sessionCredential() === null);
  const [name, setName] = useState('');
  const [email, setEmail] = useState('');
  const [phone, setPhone] = useState('');
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [saved, setSaved] = useState(false);
  const savedRef = useRef<HTMLDivElement>(null);

  const apply = (p: ProfileData) => {
    setName(p.name);
    setEmail(p.email);
    setPhone(p.phone ?? '');
  };

  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    if (signedOut) return;
    let cancelled = false;
    load().then(
      (p) => {
        if (cancelled) return;
        apply(p);
        setView('default');
      },
      (e: unknown) => {
        if (cancelled) return;
        if (e instanceof UnauthorizedError) setSignedOut(true);
        else setView('error');
      },
    );
    return () => {
      cancelled = true;
    };
  }, [load, signedOut, attempt]);

  useEffect(() => {
    if (saved) savedRef.current?.focus();
  }, [saved]);

  async function onSubmit(e: FormEvent) {
    e.preventDefault();
    setSaving(true);
    setSaved(false);
    setErrors({});
    try {
      const r = await save({ name, email, phone: phone.trim() || null });
      if (r.status === 'ok') {
        apply(r.profile);
        setSaved(true);
      } else {
        setErrors(r.fields);
      }
    } catch (err) {
      if (err instanceof UnauthorizedError) setSignedOut(true);
      else setView('error');
    } finally {
      setSaving(false);
    }
  }

  if (signedOut) return <Navigate to="/signin" replace />;
  if (view === 'loading') return <LoadingState label="Account: contact details: loading state" text="Loading contact details..." />;

  if (view === 'error') {
    return (
      <section aria-label="Account: contact details: error state">
        <div className="alert error" role="alert">
          <div>
            <strong>Something went wrong.</strong> We could not save your changes.
            <p style={{ margin: '.5rem 0 0' }}>
              <button type="button" className="btn small secondary" onClick={() => { setView('loading'); setAttempt((n) => n + 1); }}>Try again</button>
            </p>
          </div>
        </div>
      </section>
    );
  }

  return (
    <section aria-label="Account: contact details: default state">
      <h1>Your account</h1>
      <AccountTabs current="contact" />
      <div className="card" style={{ maxWidth: 640, marginTop: '1rem' }}>
        <form onSubmit={onSubmit} noValidate>
          <Field id="p-name" name="p-name" label="Full name" type="text" value={name} autoComplete="name" error={errors.name}
            onChange={(e) => setName(e.target.value)} />
          <Field id="p-em" name="p-em" label="Email" type="email" value={email} autoComplete="email" error={errors.email}
            hint="We email receipts and booking summaries here." onChange={(e) => setEmail(e.target.value)} />
          <Field id="p-ph" name="p-ph" label="Mobile phone" type="tel" value={phone} autoComplete="tel" error={errors.phone}
            hint="Used only for crew arrival messages." onChange={(e) => setPhone(e.target.value)} />
          <button className="btn" type="submit" disabled={saving}>Save changes</button>
        </form>
        {saved && (
          <div ref={savedRef} tabIndex={-1}>
            <div className="alert success" role="status">Saved. Your details are updated.</div>
          </div>
        )}
      </div>
    </section>
  );
}
