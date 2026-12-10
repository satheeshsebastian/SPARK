import { useCallback, useEffect, useState } from 'react';
import { Link, Navigate } from 'react-router-dom';
import { formatDue, type Money } from './PayOptions';
import { formatMoney } from './Packages';
import { LoadingState, UnauthorizedError, authHeaders } from './Profile';

export interface InstallmentLine {
  sequence: number;
  label: string;
  amount: Money;
  dueDate: string;
  status: 'SCHEDULED' | 'PAID' | 'PAST_DUE';
  paidUtc: string | null;
  failureReason: string | null;
}

export interface AutoRenew {
  optedIn: boolean;
  active: boolean;
  consentUtc: string | null;
  termsVersion: string | null;
  revokedUtc: string | null;
  terms: string;
  currentTermsVersion: string;
}

export interface InstallmentPlan {
  id: string;
  orderId: string;
  orderNumber: string;
  total: Money;
  installments: InstallmentLine[];
  autoRenew: AutoRenew;
  pastDue: InstallmentLine | null;
}

export interface InstallmentsApi {
  list: () => Promise<InstallmentPlan[]>;
  setAutoRenew: (planId: string, optIn: boolean, termsVersion?: string) => Promise<InstallmentPlan>;
}

export const defaultInstallmentsApi: InstallmentsApi = {
  async list() {
    const res = await fetch('/api/v1/me/installments', { headers: authHeaders() });
    if (res.status === 401) throw new UnauthorizedError();
    if (!res.ok) throw new Error('Could not load installments');
    return ((await res.json()) as { items: InstallmentPlan[] }).items;
  },
  async setAutoRenew(planId, optIn, termsVersion) {
    const res = await fetch(`/api/v1/me/installments/${encodeURIComponent(planId)}/auto-renew`, {
      method: 'PUT',
      headers: authHeaders({ 'Content-Type': 'application/json' }),
      body: JSON.stringify({ optIn, termsVersion }),
    });
    if (res.status === 401) throw new UnauthorizedError();
    if (!res.ok) throw new Error('Could not save auto-renew');
    return (await res.json()) as InstallmentPlan;
  },
};

const STATUS: Record<InstallmentLine['status'], { label: string; tag: string }> = {
  PAID: { label: 'Paid', tag: 'tag tag-success' },
  SCHEDULED: { label: 'Scheduled', tag: 'tag tag-info' },
  PAST_DUE: { label: 'Past due', tag: 'tag tag-danger' },
};

type State = { view: 'loading' } | { view: 'ready'; plans: InstallmentPlan[] } | { view: 'error' } | { view: 'signedOut' };

function consentDate(iso: string): string {
  return new Date(iso).toLocaleDateString('en-US', { month: 'short', day: 'numeric', year: 'numeric', timeZone: 'UTC' });
}

/**
 * SCR-030 Installments (states: default, past due, revoked, loading). AC-110: the full schedule with its status; AC-111: auto-renew consent
 * with its date and terms version and a one-click revoke that leaves the schedule unchanged; AC-112: a failed installment is explained and the order stays active.
 */
export function Installments({ api = defaultInstallmentsApi }: { api?: InstallmentsApi }) {
  const [state, setState] = useState<State>({ view: 'loading' });
  const [notice, setNotice] = useState<{ plan: string; text: string; kind: 'info' | 'error' } | null>(null);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    let cancelled = false;
    api.list().then(
      (plans) => !cancelled && setState({ view: 'ready', plans }),
      (e: unknown) => !cancelled && setState(e instanceof UnauthorizedError ? { view: 'signedOut' } : { view: 'error' }),
    );
    return () => {
      cancelled = true;
    };
  }, [api]);

  const change = useCallback(
    async (plan: InstallmentPlan, optIn: boolean) => {
      setBusy(true);
      try {
        const updated = await api.setAutoRenew(plan.id, optIn, optIn ? plan.autoRenew.currentTermsVersion : undefined);
        setState((s) => (s.view === 'ready' ? { view: 'ready', plans: s.plans.map((p) => (p.id === updated.id ? updated : p)) } : s));
        setNotice({
          plan: plan.id,
          kind: 'info',
          text: optIn ? 'Auto-renew is on. You can revoke it at any time.' : 'Auto-renew revoked. No renewal will be charged. Your current schedule is unchanged.',
        });
      } catch (e) {
        if (e instanceof UnauthorizedError) setState({ view: 'signedOut' });
        else setNotice({ plan: plan.id, kind: 'error', text: 'We could not save your auto-renew choice. Try again.' });
      } finally {
        setBusy(false);
      }
    },
    [api],
  );

  if (state.view === 'signedOut') return <Navigate to="/signin" replace />;

  return (
    <main>
      {state.view === 'loading' && (
        <>
          <h1>Installments</h1>
          <LoadingState label="Installments: loading state" text="Loading schedule..." />
        </>
      )}
      {state.view === 'error' && (
        <>
          <h1>Installments</h1>
          <section aria-label="Installments: error state">
            <div className="alert alert-error" role="alert">
              We could not load your installments. Try again later.
            </div>
          </section>
        </>
      )}
      {state.view === 'ready' && state.plans.length === 0 && (
        <>
          <h1>Installments</h1>
          <section aria-label="Installments: empty state" className="empty">
            <h2>No installment plans</h2>
            <p className="muted">When you pay an order in installments, the schedule appears here.</p>
            <Link to="/packages">Browse packages</Link>
          </section>
        </>
      )}
      {state.view === 'ready' &&
        state.plans.map((plan) => <Plan key={plan.id} plan={plan} notice={notice?.plan === plan.id ? notice : null} busy={busy} onChange={(v) => void change(plan, v)} />)}
    </main>
  );
}

function Plan({
  plan,
  notice,
  busy,
  onChange,
}: {
  plan: InstallmentPlan;
  notice: { text: string; kind: 'info' | 'error' } | null;
  busy: boolean;
  onChange: (optIn: boolean) => void;
}) {
  const past = plan.pastDue;
  const view = past ? 'past due' : plan.autoRenew.optedIn && !plan.autoRenew.active ? 'revoked' : 'default';
  const renew = plan.autoRenew;
  const canOptIn = !renew.active && plan.installments.some((i) => i.status !== 'PAID');

  return (
    <section aria-label={`Installments ${plan.orderNumber}: ${view} state`}>
      <h1>Installments for {plan.orderNumber}</h1>
      {past && (
        <div className="alert alert-error" role="alert">
          Installment {past.sequence} ({formatMoney(past.amount.minor)}) could not be charged. Your order is not cancelled. Update your payment method on the provider&apos;s secure
          page. <Link to="/pay/hosted" className="btn">Update payment method</Link>
        </div>
      )}
      <div className="table-wrap" role="region" aria-label={`Payment schedule for ${plan.orderNumber}`} tabIndex={0}>
        <table>
          <caption>Payment schedule</caption>
          <thead>
            <tr>
              <th scope="col">#</th>
              <th scope="col">Due</th>
              <th scope="col">Amount</th>
              <th scope="col">Status</th>
            </tr>
          </thead>
          <tbody>
            {plan.installments.map((i) => (
              <tr key={i.sequence}>
                <td>{i.sequence}</td>
                <td>{formatDue(i.dueDate)}</td>
                <td>{formatMoney(i.amount.minor)}</td>
                <td>
                  <span className={STATUS[i.status].tag}>{STATUS[i.status].label}</span>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <div className="card">
        <h2>Auto-renew</h2>
        {notice && (
          <div className={notice.kind === 'error' ? 'alert alert-error' : 'alert alert-success'} role={notice.kind === 'error' ? 'alert' : 'status'}>
            {notice.text}
          </div>
        )}
        {renew.active ? (
          <>
            <p>
              Status: On. Consent saved {renew.consentUtc ? consentDate(renew.consentUtc) : ''} (terms {renew.termsVersion}). We email you 30 days before every charge.
            </p>
            <button type="button" className="btn" disabled={busy} onClick={() => onChange(false)}>
              Revoke auto-renew
            </button>
          </>
        ) : (
          <>
            <div className="alert alert-info" role="status">
              Auto-renew is off. You can opt in again at any time.
            </div>
            {canOptIn && (
              <>
                <p className="small muted">{renew.terms}</p>
                <button type="button" className="btn" disabled={busy} onClick={() => onChange(true)}>
                  Opt in to auto-renew (terms {renew.currentTermsVersion})
                </button>
              </>
            )}
          </>
        )}
      </div>
    </section>
  );
}
