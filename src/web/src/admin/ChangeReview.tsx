import { useState, type FormEvent } from 'react';
import { Link } from 'react-router-dom';
import { call, staffSession, type Result } from './operationsApi';
import { stateShell, usePage } from './operationsShell';

export interface ChangeReviewItem {
  id: string;
  number: string;
  orderId: string;
  orderNumber: string;
  customerName: string;
  type: 'CHANGE' | 'CANCEL';
  status: 'OPEN' | 'APPROVED' | 'DENIED';
  reason: string;
  requestedDate: string | null;
  createdUtc: string;
  locationId: string | null;
  locationName: string | null;
  decisionReason: string | null;
  decidedUtc: string | null;
  refundPending: boolean;
}

export interface ChangeReviewList {
  scope: { id: string; name: string }[];
  items: ChangeReviewItem[];
}

export interface DecisionDto {
  request: ChangeReviewItem;
  auditEntryId: string;
  customerEmailed: boolean;
  refundCreated: boolean;
}

export interface ChangeReviewApi {
  list: () => Promise<Result<ChangeReviewList>>;
  decide: (id: string, decision: 'APPROVE' | 'DENY', reason: string) => Promise<Result<DecisionDto>>;
}

export const defaultApi: ChangeReviewApi = {
  list: () => call('GET', '/api/v1/staff/change-requests?status=ALL'),
  decide: (id, decision, reason) => call('POST', `/api/v1/staff/change-requests/${encodeURIComponent(id)}/decide`, { decision, reason }),
};

const roleName = (codes?: string[]) => (codes?.includes('CENTRAL_ADMIN') ? 'Central Admin' : codes?.includes('LOCATION_ADMIN') ? 'Location Admin' : 'staff');

interface Outcome {
  text: string;
  orderId?: string;
  refundNote?: boolean;
  failure?: string;
}

/** SCR-044 Change and cancel review (states: default, approved, empty, forbidden, loading; a failed decision shows an alert). */
export function ChangeReview({ api = defaultApi }: { api?: ChangeReviewApi }) {
  const [state, reload] = usePage(() => api.list(), 'cr');
  const [reasons, setReasons] = useState<Record<string, string>>({});
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [outcome, setOutcome] = useState<Outcome | null>(null);
  const [busy, setBusy] = useState(false);

  const shell = stateShell(state, 'Change and cancellation review', 'Loading requests...');
  if (shell) return shell;
  if (state.kind !== 'ok') return null;
  const { scope, items } = state.value;
  const open = items.filter((i) => i.status === 'OPEN');
  const pending = items.filter((i) => i.refundPending);
  const scopeNames = scope.map((l) => l.name).join(', ') || 'No location';

  const decide = async (e: FormEvent, item: ChangeReviewItem, decision: 'APPROVE' | 'DENY') => {
    e.preventDefault();
    setOutcome(null);
    const reason = (reasons[item.id] ?? '').trim();
    if (!reason) {
      setErrors({ ...errors, [item.id]: 'Enter a decision reason.' });
      return;
    }
    setErrors({ ...errors, [item.id]: '' });
    setBusy(true);
    try {
      const r = await api.decide(item.id, decision, reason);
      if (r.kind === 'ok') {
        const approved = decision === 'APPROVE';
        const cancel = item.type === 'CANCEL';
        setOutcome({
          text: `${item.number} ${approved ? 'approved' : 'denied'}${approved && cancel ? ' (cancellation)' : ''}. ${r.value.customerEmailed ? 'Customer emailed.' : 'The customer email could not be sent.'} Decision audited.`,
          orderId: approved && cancel ? item.orderId : undefined,
          refundNote: approved && cancel,
        });
        await reload();
      } else if (r.kind === 'invalid') setErrors({ ...errors, [item.id]: r.errors.reason ?? r.errors.decision ?? 'Check the decision.' });
      else if (r.kind === 'forbidden') setOutcome({ text: '', failure: 'Not permitted (403). This request belongs to another location. Only its Location Admin or a Central Admin can decide.' });
      else if (r.kind === 'rule') setOutcome({ text: '', failure: r.message || 'This request has already been decided.' });
      else setOutcome({ text: '', failure: 'We could not save the decision. Please try again.' });
    } catch {
      setOutcome({ text: '', failure: 'We could not save the decision. Please try again.' });
    } finally {
      setBusy(false);
    }
  };

  const view = outcome?.refundNote ? 'approved' : open.length === 0 && pending.length === 0 ? 'empty' : 'default';

  return (
    <section data-state={view} aria-label={`Change and cancellation review: ${view} state`}>
      <h1>Change and cancellation requests</h1>
      <div className="row between card flat" style={{ marginBottom: '1rem' }}>
        <span className="small">Scope: <strong>{scopeNames}</strong> - signed in as {roleName(staffSession().roles)}</span>
        <span className="tag">Location-scoped</span>
      </div>
      {outcome?.failure && <div className="alert error" role="alert">{outcome.failure}</div>}
      {outcome?.text && !outcome.refundNote && <div className="alert success" role="status">{outcome.text}</div>}
      {outcome?.refundNote && (
        <>
          <div className="alert success" role="status">
            {outcome.text} <strong>No refund was created automatically.</strong> The order now shows "refund pending admin review".
          </div>
          {outcome.orderId && <Link className="btn" to={`/admin/orders/${outcome.orderId}`}>Open order to review refund</Link>}
        </>
      )}

      {open.length === 0 && pending.length === 0 ? (
        <div className="empty">
          <h2>Queue is clear</h2>
          <p className="muted">No open requests for {scopeNames}.</p>
        </div>
      ) : (
        <>
          {open.length > 0 && (
            <div className="grid cols-2">
              {open.map((r, i) => (
                <article key={r.id} className={`card${i === 0 ? ' accent' : ''}`}>
                  <h2>{r.number} <span className="tag warning">Open</span></h2>
                  <p>
                    Order {r.orderNumber} - {r.customerName}
                    <br />
                    {r.type === 'CANCEL' ? 'Cancel whole order: ' : 'Change: '}"{r.reason}"
                    {r.requestedDate && <><br /><span className="small muted">Requested date: {r.requestedDate}</span></>}
                  </p>
                  <form noValidate onSubmit={(e) => decide(e, r, 'APPROVE')}>
                    <div className="field">
                      <label htmlFor={`cr-${r.id}`}>Decision reason <span className="visually-hidden">for {r.number}</span></label>
                      <textarea id={`cr-${r.id}`} value={reasons[r.id] ?? ''} aria-invalid={errors[r.id] ? true : undefined}
                        aria-describedby={errors[r.id] ? `cr-${r.id}-e` : undefined}
                        onChange={(e) => setReasons({ ...reasons, [r.id]: e.target.value })} />
                      {errors[r.id] && <span className="error-text" id={`cr-${r.id}-e`} role="alert">{errors[r.id]}</span>}
                    </div>
                    <div className="row">
                      <button className="btn" type="submit" disabled={busy}>Approve <span className="visually-hidden">{r.number}</span></button>
                      <button className="btn secondary" type="button" disabled={busy} onClick={(e) => decide(e, r, 'DENY')}>
                        Deny <span className="visually-hidden">{r.number}</span>
                      </button>
                    </div>
                  </form>
                </article>
              ))}
            </div>
          )}
          {pending.length > 0 && (
            <div className="card" style={{ marginTop: '1rem' }}>
              <h2>Refund pending admin review</h2>
              <ul>
                {pending.map((r) => (
                  <li key={r.id}>
                    {r.number}: order {r.orderNumber} - {r.customerName}{' '}
                    <span className="tag warning">Refund pending admin review</span>{' '}
                    <Link to={`/admin/orders/${r.orderId}`}>Open order {r.orderNumber}</Link>
                  </li>
                ))}
              </ul>
              <p className="small muted">Approving a cancellation never refunds automatically. An admin issues any refund from the order.</p>
            </div>
          )}
        </>
      )}
    </section>
  );
}
