import { Fragment, useCallback, useEffect, useState } from 'react';
import { Link, Navigate } from 'react-router-dom';
import { formatMoney } from './Packages';
import type { Money } from './PlanTiers';
import { LoadingState, UnauthorizedError, authHeaders } from './Profile';

export type GroupBy = 'home' | 'recipient';

export interface CartLineData {
  id: string;
  packageId: string;
  packageName: string;
  season: string;
  year: number;
  scope: 'INTERIOR' | 'EXTERIOR' | 'BOTH';
  parts: string[];
  tierId: string | null;
  tier: string;
  rooms: number | null;
  roomTypes: { id: string; name: string }[];
  areas: { id: string; name: string }[];
  addOns: { addOnId: string; name: string; qty: number }[];
  homeId: string | null;
  homeLabel: string | null;
  recipientName: string | null;
  price: Money;
  available: boolean;
  unavailable: { code: string; message: string; replacementHint: string } | null;
}

export interface CartGroupData {
  key: string;
  kind: 'HOME' | 'RECIPIENT' | 'SELF';
  label: string;
  subtotal: Money;
  lines: CartLineData[];
}

/** The cart (`GET /me/cart`); the UI only displays these server-calculated figures (AC-059). */
export interface CartData {
  groupBy: GroupBy;
  groups: CartGroupData[];
  lineCount: number;
  unavailableCount: number;
  subtotal: Money;
  discounts: { ruleId: string; name: string; percent: number; savings: Money }[];
  discountTotal: Money;
  capApplied: boolean;
  totalDue: Money;
}

export interface CartApi {
  load: (groupBy: GroupBy) => Promise<CartData>;
  remove: (lineId: string, groupBy: GroupBy) => Promise<CartData>;
}

async function readCart(res: Response, failure: string): Promise<CartData> {
  if (res.status === 401) throw new UnauthorizedError();
  if (!res.ok) throw new Error(failure);
  return (await res.json()) as CartData;
}

export const defaultCartApi: CartApi = {
  async load(groupBy) {
    return readCart(await fetch(`/api/v1/me/cart?groupBy=${groupBy}`, { headers: authHeaders() }), 'Could not load the cart');
  },
  async remove(lineId, groupBy) {
    const res = await fetch(`/api/v1/me/cart/lines/${encodeURIComponent(lineId)}?groupBy=${groupBy}`, { method: 'DELETE', headers: authHeaders() });
    return readCart(res, 'Could not remove the line');
  },
};

type State =
  | { view: 'loading' }
  | { view: 'default'; cart: CartData }
  | { view: 'empty' }
  | { view: 'error'; message: string }
  | { view: 'signedOut' };

const SCOPE_TEXT = { INTERIOR: 'interior only', EXTERIOR: 'exterior only', BOTH: 'interior + exterior' } as const;

/** Package name with season and year, parts taken, room count and types, exterior areas and add-ons (AC-060). */
export function describeLine(l: CartLineData): string {
  const bits = [`${l.packageName}, ${l.season} ${l.year}`, SCOPE_TEXT[l.scope]];
  if (l.scope !== 'EXTERIOR' && l.rooms !== null) {
    const types = [...new Set(l.roomTypes.map((r) => r.name))].join(', ');
    bits.push(`${l.rooms} ${l.rooms === 1 ? 'room' : 'rooms'}${types ? ` (${types})` : ''}`);
  }
  if (l.scope !== 'INTERIOR' && l.areas.length > 0) bits.push(`areas: ${l.areas.map((a) => a.name).join(', ')}`);
  if (l.addOns.length > 0) bits.push(`add-ons: ${l.addOns.map((a) => (a.qty > 1 ? `${a.name} x${a.qty}` : a.name)).join(', ')}`);
  return bits.join(', ');
}

const tierName = (t: string) => (t ? t.charAt(0) + t.slice(1).toLowerCase() : '');

/** Edit reopens the configurator with the line's values (AC-060): they are handed over in session storage. */
function rememberEdit(l: CartLineData) {
  sessionStorage.setItem('spark.cartEdit', JSON.stringify({
    lineId: l.id, packageId: l.packageId, scope: l.scope, tierId: l.tierId, rooms: l.rooms,
    roomTypeIds: l.roomTypes.map((r) => r.id), areaIds: l.areas.map((a) => a.id),
    addOns: l.addOns.map((a) => ({ addOnId: a.addOnId, qty: a.qty })), homeId: l.homeId, recipientName: l.recipientName,
  }));
}

/** SCR-019 Cart grouped by home or recipient (states: default, empty, loading, error). AC-057..AC-061. */
export function Cart({ api = defaultCartApi }: { api?: CartApi }) {
  const [state, setState] = useState<State>({ view: 'loading' });
  const [groupBy, setGroupBy] = useState<GroupBy>('home');
  const [attempt, setAttempt] = useState(0);
  const [notice, setNotice] = useState('');

  const show = useCallback((cart: CartData) => setState(cart.lineCount === 0 ? { view: 'empty' } : { view: 'default', cart }), []);
  const fail = useCallback((e: unknown, message: string) => setState(e instanceof UnauthorizedError ? { view: 'signedOut' } : { view: 'error', message }), []);

  useEffect(() => {
    let cancelled = false;
    api.load(groupBy).then(
      (c) => !cancelled && show(c),
      (e: unknown) => !cancelled && fail(e, 'We could not load your cart. Try again.'),
    );
    return () => {
      cancelled = true;
    };
  }, [api, groupBy, attempt, show, fail]);

  const retry = () => {
    setState({ view: 'loading' });
    setAttempt((n) => n + 1);
  };

  const remove = (line: CartLineData) =>
    api.remove(line.id, groupBy).then(
      (c) => {
        show(c);
        setNotice(`${line.packageName} was removed from your cart.`);
      },
      (e: unknown) => fail(e, 'We could not remove that line. Try again.'),
    );

  if (state.view === 'signedOut') return <Navigate to="/signin" replace />;
  if (state.view === 'loading') return <LoadingState label="Cart: loading state" text="Loading your cart..." />;
  if (state.view === 'empty')
    return (
      <section aria-label="Cart: empty state">
        <div className="empty card">
          <h2>Your cart is empty</h2>
          <p className="muted">Add a seasonal package to get started.</p>
          <Link className="btn" to="/packages">Browse packages</Link>
        </div>
        {notice && <p role="status" className="visually-hidden">{notice}</p>}
      </section>
    );
  if (state.view === 'error')
    return (
      <section aria-label="Cart: error state">
        <h1>Cart</h1>
        <div className="alert warn" role="alert">
          <div>
            <strong>Something went wrong.</strong> {state.message}
          </div>
        </div>
        <button type="button" className="btn" onClick={retry}>Try again</button>
      </section>
    );

  const cart = state.cart;
  const blocked = cart.unavailableCount > 0;

  return (
    <section aria-label="Cart: default state">
      <h1>Cart</h1>
      <div className="row between">
        <div role="group" aria-label="Group cart lines by">
          <button type="button" className="btn small secondary" aria-pressed={groupBy === 'home'} onClick={() => setGroupBy('home')}>By home</button>{' '}
          <button type="button" className="btn small secondary" aria-pressed={groupBy === 'recipient'} onClick={() => setGroupBy('recipient')}>By recipient</button>
        </div>
      </div>
      <p role="status" className="visually-hidden">{notice}</p>
      {blocked && (
        <div className="alert warn" role="alert">
          <div>
            <strong>{cart.unavailableCount === 1 ? 'One package is no longer available.' : `${cart.unavailableCount} packages are no longer available.`}</strong>{' '}
            They are left out of your total. Remove or replace them before you check out.
          </div>
        </div>
      )}
      <div className="layout-2">
        <div className="stack">
          {cart.groups.map((g) => (
            <section className="card" key={g.key} aria-label={g.label}>
              <h2>{g.label}</h2>
              <div className="table-wrap" role="region" aria-label={`Lines for ${g.label}`} tabIndex={0}>
                <table>
                  <caption className="visually-hidden">Lines for {g.label}</caption>
                  <thead>
                    <tr><th scope="col">Package and scope</th><th scope="col">Tier</th><th scope="col">Price</th><th scope="col">Actions</th></tr>
                  </thead>
                  <tbody>
                    {g.lines.map((l) => (
                      <tr key={l.id}>
                        <th scope="row">
                          {describeLine(l)}
                          {!l.available && l.unavailable && (
                            <span className="small" role="alert">
                              <br /><strong>Unavailable:</strong> {l.unavailable.message} {l.unavailable.replacementHint}
                            </span>
                          )}
                        </th>
                        <td>{tierName(l.tier)}</td>
                        <td>{l.available ? formatMoney(l.price.minor) : 'Not included'}</td>
                        <td>
                          {l.available ? (
                            <Link to={`/plan-builder/${l.id}/configure?cartLine=${l.id}`} onClick={() => rememberEdit(l)}>
                              {l.recipientName && !l.homeId ? 'Edit gift' : 'Edit'}
                            </Link>
                          ) : (
                            <Link to="/packages">Replace</Link>
                          )}{' '}
                          &middot;{' '}
                          <button type="button" className="btn small secondary" aria-label={`Remove ${l.packageName}`} onClick={() => void remove(l)}>Remove</button>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                  <tfoot>
                    <tr><th scope="row">Subtotal</th><td /><td>{formatMoney(g.subtotal.minor)}</td><td /></tr>
                  </tfoot>
                </table>
              </div>
            </section>
          ))}
        </div>
        <aside className="card" aria-label="Order summary">
          <h2>Order summary</h2>
          <dl className="kv">
            <dt>Subtotal</dt>
            <dd>{formatMoney(cart.subtotal.minor)}</dd>
            {cart.discounts.map((d) => (
              <Fragment key={d.ruleId}>
                <dt>{d.name}</dt>
                <dd>-{formatMoney(d.savings.minor)}</dd>
              </Fragment>
            ))}
            <dt>{cart.capApplied ? 'Discounts (capped)' : 'Discounts'}</dt>
            <dd>-{formatMoney(cart.discountTotal.minor)}</dd>
            <dt>Estimated tax</dt>
            <dd>Set at checkout</dd>
          </dl>
          <p className="row between"><strong>Total</strong><strong className="price">{formatMoney(cart.totalDue.minor)}</strong></p>
          {blocked ? (
            <button type="button" className="btn" disabled aria-describedby="cart-blocked">Check out</button>
          ) : (
            <Link className="btn" to="/checkout">Check out</Link>
          )}
          {blocked && <p id="cart-blocked" className="small muted">Remove or replace the unavailable packages to continue.</p>}
        </aside>
      </div>
    </section>
  );
}
