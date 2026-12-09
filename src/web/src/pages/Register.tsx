import { useState, type FormEvent } from 'react';
import { Link } from 'react-router-dom';

export type RegisterPayload = { name: string; email: string; password: string };
type FieldErrors = Partial<Record<'name' | 'email' | 'password', string>>;
export type RegisterResult = { ok: true } | { ok: false; fields: FieldErrors };

const EMAIL_ERR = 'Enter a valid email address, like name@example.com.';
const PW_ERR = 'Password must be at least 12 characters and include a number and a symbol.';
const NAME_ERR = 'Enter your full name.';

export function validateRegister(p: RegisterPayload): FieldErrors {
  const fields: FieldErrors = {};
  if (!p.name.trim()) fields.name = NAME_ERR;
  if (!/^[^@\s]+@[^@\s]+\.[^@\s]+$/.test(p.email.trim())) fields.email = EMAIL_ERR;
  if (p.password.length < 12 || !/\d/.test(p.password) || !/[^\p{L}\p{N}\s]/u.test(p.password)) fields.password = PW_ERR;
  return fields;
}

export async function registerRequest(p: RegisterPayload): Promise<RegisterResult> {
  const res = await fetch('/api/v1/auth/register', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ name: p.name.trim(), email: p.email.trim(), password: p.password }),
  });
  if (res.status === 202) return { ok: true };
  if (res.status === 422) {
    const body = (await res.json()) as { fields?: FieldErrors };
    return { ok: false, fields: body.fields ?? { password: PW_ERR } };
  }
  throw new Error('Registration failed');
}

/** SCR-002 Create account (states: default, error, success). */
export function Register({ submit = registerRequest }: { submit?: (p: RegisterPayload) => Promise<RegisterResult> }) {
  const [name, setName] = useState('');
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [terms, setTerms] = useState(false);
  const [errors, setErrors] = useState<FieldErrors>({});
  const [formError, setFormError] = useState<string | null>(null);
  const [sentTo, setSentTo] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  async function onSubmit(e: FormEvent) {
    e.preventDefault();
    const payload = { name, email, password };
    const local = validateRegister(payload);
    setFormError(null);
    if (Object.keys(local).length > 0) {
      setErrors(local);
      return;
    }
    setBusy(true);
    try {
      const r = await submit(payload);
      if (r.ok) {
        setErrors({});
        setSentTo(email.trim());
      } else setErrors(r.fields);
    } catch {
      setErrors({});
      setFormError('We could not create your account right now. Please try again.');
    } finally {
      setBusy(false);
    }
  }

  if (sentTo) {
    return (
      <section aria-label="Create account: success state">
        <div className="card accent" style={{ maxWidth: 520, margin: 'auto' }}>
          <h1>Check your email</h1>
          <div className="alert success" role="status">
            <span>
              We sent a verification link to <strong>{sentTo}</strong>. It expires in 24 hours.
            </span>
          </div>
          <Link className="btn" to="/signin">Continue to sign in</Link>
        </div>
      </section>
    );
  }

  const count = Object.keys(errors).length;
  return (
    <section aria-label={count || formError ? 'Create account: error state' : 'Create account: default state'}>
      <div className="card accent" style={{ maxWidth: 520, margin: 'auto' }}>
        <h1>Create your account</h1>
        {count === 0 && !formError && <p className="muted">Homeowners only. We never store card details.</p>}
        {count > 0 && (
          <div className="alert error" role="alert">
            Please fix the {count} {count === 1 ? 'field' : 'fields'} below.
          </div>
        )}
        {formError && <div className="alert error" role="alert">{formError}</div>}
        <form onSubmit={onSubmit} noValidate>
          <div className="field">
            <label htmlFor="fn">Full name <span aria-hidden="true">*</span><span className="visually-hidden">(required)</span></label>
            <input id="fn" name="fn" type="text" value={name} autoComplete="name" required
              onChange={(e) => setName(e.target.value)}
              aria-invalid={errors.name ? true : undefined} aria-describedby={errors.name ? 'fn-e' : undefined} />
            {errors.name && <span className="error-text" id="fn-e">{errors.name}</span>}
          </div>
          <div className="field">
            <label htmlFor="em">Email <span aria-hidden="true">*</span><span className="visually-hidden">(required)</span></label>
            <input id="em" name="em" type="email" value={email} autoComplete="email" required
              onChange={(e) => setEmail(e.target.value)}
              aria-invalid={errors.email ? true : undefined} aria-describedby={errors.email ? 'em-e' : undefined} />
            {errors.email && <span className="error-text" id="em-e">{errors.email}</span>}
          </div>
          <div className="field">
            <label htmlFor="pw">Password <span aria-hidden="true">*</span><span className="visually-hidden">(required)</span></label>
            <input id="pw" name="pw" type="password" value={password} autoComplete="new-password" required
              onChange={(e) => setPassword(e.target.value)}
              aria-invalid={errors.password ? true : undefined} aria-describedby={errors.password ? 'pw-e' : 'pw-h'} />
            {errors.password ? (
              <span className="error-text" id="pw-e">{errors.password}</span>
            ) : (
              <span className="hint" id="pw-h">At least 12 characters, with a number and a symbol.</span>
            )}
          </div>
          <label className="check" htmlFor="terms">
            <input type="checkbox" id="terms" name="terms" checked={terms} onChange={(e) => setTerms(e.target.checked)} />
            <span>I accept the <a href="/privacy">terms and privacy notice</a></span>
          </label>
          <button className="btn" type="submit" disabled={busy} aria-disabled={busy}>Create account</button>
        </form>
        <p className="small">Already registered? <Link to="/signin">Sign in</Link></p>
      </div>
    </section>
  );
}
