import { useEffect, useRef, useState, type FormEvent } from 'react';
import { Link, Navigate, useSearchParams } from 'react-router-dom';
import { Field } from '../components/Field';
import { currentPlanId, defaultPlanBuilderApi, type PlanLineData } from './PlanBuilder';
import { LoadingState, UnauthorizedError, authHeaders, sessionCredential } from './Profile';

export const REQUEST_TYPES = [
  'Large outdoor inflatable or display',
  'Tall tree (over 9 ft)',
  'Accessibility accommodation',
  'Other',
];

export const MIN_DESCRIPTION = 10;

export interface SpecialtySubmission {
  planLineId: string;
  requestType: string;
  description: string;
  acknowledged: boolean;
}

export type SubmitResult = { status: 'ok' } | { status: 'invalid'; fields: Record<string, string> };

export interface SpecialtyApi {
  listLines: (planId: string) => Promise<PlanLineData[]>;
  submit: (s: SpecialtySubmission) => Promise<SubmitResult>;
}

export const defaultSpecialtyApi: SpecialtyApi = {
  listLines: (planId) => defaultPlanBuilderApi.listLines(planId),
  async submit(s) {
    const res = await fetch('/api/v1/me/specialty-requests', {
      method: 'POST',
      headers: authHeaders({ 'Content-Type': 'application/json' }),
      body: JSON.stringify(s),
    });
    if (res.status === 401) throw new UnauthorizedError();
    if (res.status === 201) return { status: 'ok' };
    if (res.status === 400 || res.status === 404) {
      const b = (await res.json().catch(() => ({}))) as { errors?: Record<string, string>; message?: string };
      return { status: 'invalid', fields: b.errors ?? { planLineId: b.message ?? 'We could not find that plan line.' } };
    }
    throw new Error('Could not send request');
  },
};

type View = 'loading' | 'ready' | 'error' | 'sent';

/** SCR-017 Specialty request / custom quote (states: default, error, loading). AC-044, AC-045. */
export function Specialty({ api = defaultSpecialtyApi }: { api?: SpecialtyApi }) {
  const [params] = useSearchParams();
  const [signedOut, setSignedOut] = useState(sessionCredential() === null);
  const [view, setView] = useState<View>('loading');
  const [attempt, setAttempt] = useState(0);
  const [lines, setLines] = useState<PlanLineData[]>([]);
  const [lineId, setLineId] = useState(params.get('line') ?? '');
  const [type, setType] = useState(REQUEST_TYPES[0]);
  const [description, setDescription] = useState('');
  const [ack, setAck] = useState(false);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [busy, setBusy] = useState(false);
  const [failed, setFailed] = useState(false);
  const done = useRef<HTMLDivElement>(null);

  useEffect(() => {
    if (signedOut) return;
    let cancelled = false;
    api.listLines(currentPlanId()).then(
      (l) => {
        if (cancelled) return;
        setLines(l);
        setLineId((cur) => (l.some((x) => x.id === cur) ? cur : l.length === 1 ? l[0].id : ''));
        setView('ready');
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
  }, [api, signedOut, attempt]);

  useEffect(() => {
    if (view === 'sent') done.current?.focus();
  }, [view]);

  if (signedOut) return <Navigate to="/signin" replace />;
  if (view === 'loading') return <LoadingState label="Specialty decor request: loading state" text="Loading request form..." />;
  if (view === 'error') {
    return (
      <section aria-label="Specialty decor request: error state">
        <h1>Request specialty decor</h1>
        <div className="alert error" role="alert">
          <div>
            <strong>Something went wrong.</strong> We could not load the request form.{' '}
            <button type="button" className="btn small secondary" onClick={() => { setView('loading'); setAttempt((n) => n + 1); }}>Try again</button>
          </div>
        </div>
      </section>
    );
  }
  if (view === 'sent') {
    return (
      <section aria-label="Specialty decor request: default state">
        <h1>Request specialty decor</h1>
        <div ref={done} tabIndex={-1}>
          <div className="alert success" role="status">
            Request sent. Your plan line is flagged <strong>Custom quote needed</strong>. We will reply within 1 business day.
          </div>
          <Link className="btn" to="/cart">Continue to cart</Link>
        </div>
      </section>
    );
  }

  async function submit(e: FormEvent) {
    e.preventDefault();
    if (busy) return;
    const next: Record<string, string> = {};
    if (!lineId) next.planLineId = 'Choose the plan line this request is for.';
    if (description.trim().length < MIN_DESCRIPTION) next.description = `Please describe your request (at least ${MIN_DESCRIPTION} characters).`;
    if (!ack) next.acknowledged = 'Please confirm you understand this cost is to be quoted.';
    setErrors(next);
    setFailed(false);
    if (Object.keys(next).length > 0) return;
    setBusy(true);
    try {
      const r = await api.submit({ planLineId: lineId, requestType: type, description: description.trim(), acknowledged: ack });
      if (r.status === 'ok') setView('sent');
      else setErrors(r.fields);
    } catch (err) {
      if (err instanceof UnauthorizedError) setSignedOut(true);
      else setFailed(true);
    } finally {
      setBusy(false);
    }
  }

  const summary = errors.description ?? errors.planLineId ?? errors.acknowledged ?? errors.requestType;
  const lineLabel = (l: PlanLineData) => `${l.season} ${l.year} - ${l.packageName}`;

  return (
    <section aria-label={summary || failed ? 'Specialty decor request: error state' : 'Specialty decor request: default state'}>
      <h1>Request specialty decor</h1>
      <p className="muted">Tell us what you have in mind. A crew lead will send a custom quote; this line is not charged until you accept it.</p>
      {summary && <div className="alert error" role="alert">{summary}</div>}
      {failed && <div className="alert error" role="alert"><strong>Something went wrong.</strong> Your request was not sent. Please try again.</div>}
      {lines.length === 0 ? (
        <div className="empty card">
          <h2>No plan lines yet</h2>
          <p className="muted">Add a season to your plan first, then request specialty decor for it.</p>
          <Link className="btn" to="/plan-builder">Open plan builder</Link>
        </div>
      ) : (
        <form className="card" style={{ maxWidth: 680 }} onSubmit={(e) => void submit(e)} noValidate>
          <Field
            id="sp-line"
            label="Which plan line?"
            error={errors.planLineId}
            render={(aria) => (
              <select {...aria} value={lineId} onChange={(e) => setLineId(e.target.value)}>
                <option value="">Choose a plan line</option>
                {lines.map((l) => (
                  <option key={l.id} value={l.id}>{lineLabel(l)}</option>
                ))}
              </select>
            )}
          />
          <Field
            id="sp-type"
            label="What do you need?"
            error={errors.requestType}
            render={(aria) => (
              <select {...aria} value={type} onChange={(e) => setType(e.target.value)}>
                {REQUEST_TYPES.map((t) => (
                  <option key={t}>{t}</option>
                ))}
              </select>
            )}
          />
          <Field
            id="sp-desc"
            label="Describe your request"
            error={errors.description}
            render={(aria) => (
              <textarea {...aria} value={description} maxLength={1000} onChange={(e) => setDescription(e.target.value)} />
            )}
          />
          <label className="check" htmlFor="sp-ack">
            <input type="checkbox" id="sp-ack" name="sp-ack" checked={ack} aria-invalid={errors.acknowledged ? true : undefined} onChange={(e) => setAck(e.target.checked)} />
            <span>I understand this cost is <strong>to be quoted</strong> and is not included in my payable total until I approve it.</span>
          </label>
          {errors.acknowledged && errors.acknowledged !== summary && <span className="error-text" role="alert">{errors.acknowledged}</span>}
          <button className="btn" type="submit" disabled={busy}>Submit request</button>
        </form>
      )}
    </section>
  );
}
