import { useState, type FormEvent } from 'react';
import { Link, useParams } from 'react-router-dom';
import { call, dollars, shortDate, STATUS_LABEL, type OrderDetailDto, type Result } from './operationsApi';
import { stateShell, usePage } from './operationsShell';

export interface RefundOutcome {
  refunded: { amount: number; minor: number; currency: string };
  refundable: { amount: number; minor: number; currency: string };
}

export interface OrderAdminApi {
  load: (id: string) => Promise<Result<OrderDetailDto>>;
  setStatus: (id: string, status: string, note: string) => Promise<Result<{ status: string; label: string; note: string | null }>>;
  refund: (id: string, amountMinor: number | null, reason: string) => Promise<Result<RefundOutcome>>;
}

export const defaultApi: OrderAdminApi = {
  load: (id) => call<OrderDetailDto>('GET', `/api/v1/staff/orders/${encodeURIComponent(id)}`),
  setStatus: (id, status, note) => call('POST', `/api/v1/staff/orders/${encodeURIComponent(id)}/status`, { status, note: note || null }),
  refund: (id, amountMinor, reason) => call('POST', `/api/v1/staff/orders/${encodeURIComponent(id)}/refund`, { amountMinor, reason }),
};

/** SCR-042 Order admin: read-only snapshot, staff status (AC-091), refund (AC-092, AC-093) and masked contact for crew managers (AC-094). */
export function OrderAdmin({ api = defaultApi, orderId }: { api?: OrderAdminApi; orderId?: string }) {
  const params = useParams();
  const id = orderId ?? params.id ?? '';
  const [state, reload] = usePage(() => api.load(id), id);
  const [status, setStatus] = useState('');
  const [note, setNote] = useState('');
  const [amount, setAmount] = useState('');
  const [reason, setReason] = useState('');
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [message, setMessage] = useState<{ kind: 'success' | 'error'; text: string } | null>(null);
  const [busy, setBusy] = useState(false);

  const shell = stateShell(state, 'Order', 'Loading order...');
  if (shell) return shell;
  if (state.kind !== 'ok') return null;

  const d = state.value;
  const o = d.order;
  const crew = o.customer.masked;
  const currentStatus = status || o.status;

  const run = async (work: () => Promise<void>) => {
    setBusy(true);
    setMessage(null);
    setErrors({});
    try {
      await work();
    } catch {
      setMessage({ kind: 'error', text: 'We could not save that. Please try again.' });
    } finally {
      setBusy(false);
    }
  };

  const failure = (r: Exclude<Result<unknown>, { kind: 'ok' }>) => {
    if (r.kind === 'forbidden') setMessage({ kind: 'error', text: 'Not permitted. Your role cannot do this. Ask a Central Admin.' });
    else if (r.kind === 'invalid') setErrors(r.errors);
    else if (r.kind === 'rule') setMessage({ kind: 'error', text: r.message || 'That change is not allowed.' });
    else if (r.kind === 'unauthenticated') setMessage({ kind: 'error', text: 'Sign in to continue.' });
    else setMessage({ kind: 'error', text: 'We could not find that order.' });
  };

  const onStatus = (e: FormEvent) => {
    e.preventDefault();
    return run(async () => {
      const r = await api.setStatus(o.orderId, currentStatus, note);
      if (r.kind !== 'ok') return failure(r);
      setMessage({ kind: 'success', text: `Status saved: ${r.value.label}. The customer sees it on their order.` });
      await reload();
    });
  };

  const onRefund = (e: FormEvent) => {
    e.preventDefault();
    return run(async () => {
      const minor = amount.trim() === '' ? null : Math.round(Number(amount) * 100);
      const r = await api.refund(o.orderId, minor !== null && Number.isFinite(minor) ? minor : null, reason.trim());
      if (r.kind !== 'ok') return failure(r);
      setMessage({ kind: 'success', text: 'Refund recorded and written to the audit log.' });
      setAmount('');
      setReason('');
      await reload();
    });
  };

  return (
    <section data-state={d.giftSent ? 'gift' : 'default'} aria-label={`Order ${o.orderNumber}: ${d.giftSent ? 'gift' : 'default'} state`}>
      <h1>Order {o.orderNumber}</h1>
      <p className="muted"><Link to="/admin/bookings">Back to bookings</Link></p>
      {message && <div className={`alert ${message.kind}`} role={message.kind === 'error' ? 'alert' : 'status'}>{message.text}</div>}

      <div className="card">
        <h2>Snapshot</h2>
        <p className="muted small">Read-only. Catalog edits do not change it.</p>
        <p>
          <strong>{o.customer.name}</strong>{o.customer.phone ? ` - ${o.customer.phone}` : ''}{o.customer.email ? ` - ${o.customer.email}` : ''}<br />
          {o.address} - {o.home}<br />
          {o.packageAndScope}{o.serviceDate ? ` - ${shortDate(o.serviceDate)}` : ''}
        </p>
        {crew && <p className="muted small">Contact details are masked and prices are hidden for your role.</p>}
        <ul>
          {d.lines.map((l, i) => (
            <li key={i}>
              {l.description} ({l.tier}, {l.scope}){l.total ? ` - ${dollars(l.total)}` : ''}
              {l.items.length > 0 && <ul>{l.items.map((x, j) => <li key={j}>{x}</li>)}</ul>}
            </li>
          ))}
        </ul>
        {o.total && <p><strong>Total {dollars(o.total)}</strong></p>}
      </div>

      <div className="card" style={{ marginTop: '1rem' }}>
        <h2>Status</h2>
        <form onSubmit={onStatus} noValidate>
          <div className="field">
            <label htmlFor="o-status">Status</label>
            <select id="o-status" value={currentStatus} onChange={(e) => setStatus(e.target.value)}>
              {Object.entries(STATUS_LABEL).map(([v, l]) => <option key={v} value={v}>{l}</option>)}
            </select>
            {errors.status && <span className="error-text">{errors.status}</span>}
          </div>
          <div className="field">
            <label htmlFor="o-note">Note for the customer</label>
            <input id="o-note" type="text" value={note} onChange={(e) => setNote(e.target.value)} />
          </div>
          <button className="btn" type="submit" disabled={busy}>Save status</button>
        </form>
      </div>

      <div className="card" style={{ marginTop: '1rem' }}>
        <h2>Refund (admin only)</h2>
        {crew ? (
          <div className="alert error" role="alert">Not permitted. Your role (Location Crew Manager) cannot issue refunds. Ask a Central Admin.</div>
        ) : d.giftSent ? (
          <div className="alert warning" role="status">
            <strong>Not refundable.</strong> This order includes a gift that has already been sent, so it cannot be refunded (gift terms).
          </div>
        ) : (
          <form onSubmit={onRefund} noValidate>
            <p className="muted small">Refundable: {dollars(d.refundable)}. Already refunded: {dollars(d.refunded)}.</p>
            <div className="field">
              <label htmlFor="r-amount">Amount</label>
              <input id="r-amount" type="number" min={0} step="0.01" value={amount} onChange={(e) => setAmount(e.target.value)} aria-invalid={errors.amount ? true : undefined} />
              {errors.amount && <span className="error-text">{errors.amount}</span>}
            </div>
            <div className="field">
              <label htmlFor="r-reason">Reason</label>
              <input id="r-reason" type="text" value={reason} onChange={(e) => setReason(e.target.value)} aria-invalid={errors.reason ? true : undefined} />
              {errors.reason && <span className="error-text">{errors.reason}</span>}
            </div>
            <button className="btn danger" type="submit" disabled={busy}>Issue refund</button>
          </form>
        )}
        {d.refunds.length > 0 && (
          <ul className="small">
            {d.refunds.map((r) => <li key={r.id}>{dollars(r.amount)} - {r.reason}</li>)}
          </ul>
        )}
      </div>

      <aside className="card flat" style={{ marginTop: '1rem' }}>
        <h2>Open requests</h2>
        {d.openRequests.length === 0 ? <p className="muted">None.</p> : <ul>{d.openRequests.map((x, i) => <li key={i}>{x}</li>)}</ul>}
      </aside>
    </section>
  );
}
