import { useCallback, useEffect, useState } from 'react';
import { Link, Navigate } from 'react-router-dom';
import { formatMoney } from './Packages';
import { LoadingState, UnauthorizedError, authHeaders } from './Profile';

export type OrderStatus = 'CONFIRMED' | 'CHANGE_REQUESTED' | 'COMPLETED';

export interface Money {
  minor: number;
}

export interface OrderSummary {
  id: string;
  orderNumber: string;
  placedUtc: string;
  status: OrderStatus;
  total: Money;
  plan: string;
  bookingSummary: string[];
  openRequestNumber: string | null;
}

export interface SnapshotItem {
  scope: string;
  item: string;
  sku: string;
  qty: number;
  qualityNote: string | null;
}

export interface SnapshotLine {
  lineId: string;
  packageName: string;
  tier: string;
  scope: string;
  parts: string[];
  description: string;
  serviceDate: string | null;
  homeLabel: string | null;
  interior: { defaultRooms: number; rooms: number; roomTypes: string[]; base: Money; extraRooms: number; extraRoomPrice: Money; items: SnapshotItem[] } | null;
  exterior: { areas: string[]; base: Money; items: SnapshotItem[] } | null;
  addOns: { item: string; qty: number; price: Money; total: Money }[];
  total: Money;
}

export interface OrderSnapshotData {
  snapshotVersion: number;
  configVersion: string;
  lines: SnapshotLine[];
}

export interface ChangeRequestData {
  id: string;
  number: string;
  orderId: string;
  type: 'CHANGE' | 'CANCEL';
  status: 'OPEN' | 'APPROVED' | 'DENIED';
  reason: string;
  createdUtc: string;
  locationName: string | null;
}

export interface OrderDetailData {
  summary: OrderSummary;
  payMode: 'FULL' | 'INSTALLMENTS';
  installmentCount: number;
  amountPaidNow: Money;
  total: Money;
  snapshot: OrderSnapshotData;
  requests: ChangeRequestData[];
}

export type SubmitOutcome = { status: 'ok'; request: ChangeRequestData; message: string } | { status: 'invalid'; message: string };

export interface OrdersApi {
  list: () => Promise<OrderSummary[]>;
  get: (id: string) => Promise<OrderDetailData>;
  submit: (id: string, type: 'CHANGE' | 'CANCEL', reason: string) => Promise<SubmitOutcome>;
}

export const defaultOrdersApi: OrdersApi = {
  async list() {
    const res = await fetch('/api/v1/me/orders', { headers: authHeaders() });
    if (res.status === 401) throw new UnauthorizedError();
    if (!res.ok) throw new Error('Could not load orders');
    return ((await res.json()) as { items: OrderSummary[] }).items;
  },
  async get(id) {
    const res = await fetch(`/api/v1/me/orders/${encodeURIComponent(id)}`, { headers: authHeaders() });
    if (res.status === 401) throw new UnauthorizedError();
    if (!res.ok) throw new Error('Could not load order');
    return (await res.json()) as OrderDetailData;
  },
  async submit(id, type, reason) {
    const res = await fetch(`/api/v1/me/orders/${encodeURIComponent(id)}/change-requests`, {
      method: 'POST',
      headers: authHeaders({ 'Content-Type': 'application/json' }),
      body: JSON.stringify({ type, reason }),
    });
    if (res.status === 401) throw new UnauthorizedError();
    if (res.status === 400) {
      const b = (await res.json().catch(() => ({}))) as { errors?: Record<string, string> };
      return { status: 'invalid', message: b.errors?.reason ?? b.errors?.type ?? 'Check your request and try again.' };
    }
    if (!res.ok) throw new Error('Could not send request');
    const b = (await res.json()) as { request: ChangeRequestData; message: string };
    return { status: 'ok', request: b.request, message: b.message };
  },
};

export const orderDate = (iso: string) => new Date(iso).toLocaleDateString('en-US', { month: 'short', day: 'numeric', year: 'numeric', timeZone: 'UTC' });

export const STATUS_LABEL: Record<OrderStatus, string> = { CONFIRMED: 'Confirmed', CHANGE_REQUESTED: 'Change requested', COMPLETED: 'Completed' };
const STATUS_TAG: Record<OrderStatus, string> = { CONFIRMED: 'info', CHANGE_REQUESTED: 'warning', COMPLETED: 'success' };

type State = { view: 'loading' } | { view: 'default'; orders: OrderSummary[] } | { view: 'empty' } | { view: 'error' } | { view: 'signedOut' };

/** SCR-027 Orders: every order with its current service status and booking summary (states: default, empty, loading, error). AC-077. */
export function Orders({ api = defaultOrdersApi }: { api?: OrdersApi }) {
  const [state, setState] = useState<State>({ view: 'loading' });
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    let cancelled = false;
    api.list().then(
      (orders) => !cancelled && setState(orders.length === 0 ? { view: 'empty' } : { view: 'default', orders }),
      (e: unknown) => !cancelled && setState(e instanceof UnauthorizedError ? { view: 'signedOut' } : { view: 'error' }),
    );
    return () => {
      cancelled = true;
    };
  }, [api, attempt]);

  const retry = useCallback(() => {
    setState({ view: 'loading' });
    setAttempt((n) => n + 1);
  }, []);

  if (state.view === 'signedOut') return <Navigate to="/signin" replace />;
  if (state.view === 'loading') return <LoadingState label="My orders: loading state" text="Loading orders..." />;
  if (state.view === 'error')
    return (
      <section aria-label="My orders: error state">
        <h1>My orders</h1>
        <div className="alert error" role="alert">
          <div>
            <strong>Something went wrong.</strong> Orders could not be loaded.
            <p style={{ margin: '.5rem 0 0' }}>
              <button type="button" className="btn small secondary" onClick={retry}>Try again</button>
            </p>
          </div>
        </div>
      </section>
    );
  if (state.view === 'empty')
    return (
      <section aria-label="My orders: empty state">
        <h1>My orders</h1>
        <div className="empty">
          <h2>No orders yet</h2>
          <p className="muted">When you book a plan, you can track every step here.</p>
          <Link className="btn" to="/plan-builder">Build a plan</Link>
        </div>
      </section>
    );

  return (
    <section aria-label="My orders: default state">
      <h1>My orders</h1>
      <div className="table-wrap" role="region" aria-label="Orders" tabIndex={0}>
        <table>
          <caption>Orders</caption>
          <thead>
            <tr>
              <th scope="col">Order</th>
              <th scope="col">Placed</th>
              <th scope="col">Plan</th>
              <th scope="col">Status</th>
              <th scope="col" className="num">Total</th>
              <th scope="col"><span className="visually-hidden">Actions</span></th>
            </tr>
          </thead>
          <tbody>
            {state.orders.map((o) => (
              <tr key={o.id}>
                <td>{o.orderNumber}</td>
                <td>{orderDate(o.placedUtc)}</td>
                <td>
                  {o.plan}
                  <ul className="small muted">
                    {o.bookingSummary.map((b, i) => (
                      <li key={i}>{b}</li>
                    ))}
                  </ul>
                </td>
                <td><span className={`tag ${STATUS_TAG[o.status]}`}>{STATUS_LABEL[o.status]}</span></td>
                <td className="num">{formatMoney(o.total.minor)}</td>
                <td>
                  <Link to={`/orders/${o.id}`} aria-label={`${o.status === 'COMPLETED' ? 'View' : 'Track'} order ${o.orderNumber}`}>
                    {o.status === 'COMPLETED' ? 'View' : 'Track'}
                  </Link>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </section>
  );
}
