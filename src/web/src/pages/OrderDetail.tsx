import { useCallback, useEffect, useState } from 'react';
import { Link, Navigate, useParams } from 'react-router-dom';
import { defaultOrdersApi, orderDate, STATUS_LABEL, type OrderDetailData, type OrdersApi, type SnapshotItem, type SnapshotLine } from './Orders';
import { formatMoney } from './Packages';
import { LoadingState, UnauthorizedError } from './Profile';

type State = { view: 'loading' } | { view: 'default'; order: OrderDetailData } | { view: 'error' } | { view: 'signedOut' };

const usd = (minor: number) => formatMoney(minor);

/** "Entryway: 2 Wreath; Porch: 4 Garland" from the snapshot items, grouped by room or area. */
function itemsByScope(items: SnapshotItem[]): string {
  const groups = new Map<string, string[]>();
  for (const i of items) groups.set(i.scope, [...(groups.get(i.scope) ?? []), `${i.qty} ${i.item}`]);
  return [...groups].map(([scope, list]) => `${scope}: ${list.join(', ')}`).join('; ');
}

function SnapshotRows({ line, many }: { line: SnapshotLine; many: boolean }) {
  const prefix = many ? `${line.packageName}: ` : '';
  const interiorPrice = line.interior ? line.interior.base.minor + line.interior.extraRooms * line.interior.extraRoomPrice.minor : 0;
  return (
    <>
      {line.interior && (
        <tr>
          <th scope="row">{prefix}Interior</th>
          <td>{line.packageName}, {line.interior.rooms} rooms: {line.interior.roomTypes.join(', ')}</td>
          <td>{line.tier}</td>
          <td>{usd(interiorPrice)}</td>
        </tr>
      )}
      {line.exterior && (
        <tr>
          <th scope="row">{prefix}Exterior</th>
          <td>{line.exterior.areas.join(', ')}{line.exterior.items.length > 0 ? `: ${itemsByScope(line.exterior.items)}` : ''}</td>
          <td>{line.tier}</td>
          <td>{usd(line.exterior.base.minor)}</td>
        </tr>
      )}
      {line.addOns.length > 0 && (
        <tr>
          <th scope="row">{prefix}Add-ons</th>
          <td>{line.addOns.map((a) => `${a.item} x${a.qty}`).join('; ')}</td>
          <td>-</td>
          <td>{usd(line.addOns.reduce((s, a) => s + a.total.minor, 0))}</td>
        </tr>
      )}
    </>
  );
}

/** SCR-028 Order detail with the package snapshot, exactly as purchased (states: default, loading). AC-077, AC-078. */
export function OrderDetail({ api = defaultOrdersApi }: { api?: OrdersApi }) {
  const { id = '' } = useParams();
  const [state, setState] = useState<State>({ view: 'loading' });
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    let cancelled = false;
    api.get(id).then(
      (order) => !cancelled && setState({ view: 'default', order }),
      (e: unknown) => !cancelled && setState(e instanceof UnauthorizedError ? { view: 'signedOut' } : { view: 'error' }),
    );
    return () => {
      cancelled = true;
    };
  }, [api, id, attempt]);

  const retry = useCallback(() => {
    setState({ view: 'loading' });
    setAttempt((n) => n + 1);
  }, []);

  if (state.view === 'signedOut') return <Navigate to="/signin" replace />;
  if (state.view === 'loading')
    return (
      <section aria-label="Order detail: loading state">
        <div className="card" aria-busy="true">
          <LoadingState label="Loading order" text="Loading order..." />
        </div>
      </section>
    );
  if (state.view === 'error')
    return (
      <section aria-label="Order detail: error state">
        <div className="alert error" role="alert">
          <div>
            <strong>Something went wrong.</strong> This order could not be loaded.
            <p style={{ margin: '.5rem 0 0' }}>
              <button type="button" className="btn small secondary" onClick={retry}>Try again</button>{' '}
              <Link to="/orders">Back to orders</Link>
            </p>
          </div>
        </div>
      </section>
    );

  const { order } = state;
  const { snapshot, summary } = order;
  const many = snapshot.lines.length > 1;
  const items = snapshot.lines.flatMap((l) => [
    ...(l.interior?.items.map((i) => ({ part: 'Interior', ...i, line: l })) ?? []),
    ...(l.exterior?.items.map((i) => ({ part: 'Exterior', ...i, line: l })) ?? []),
  ]);
  const dated = snapshot.lines.filter((l) => l.serviceDate);

  return (
    <section aria-label="Order detail: default state">
      <h1>Order {summary.orderNumber}: {STATUS_LABEL[summary.status].toLowerCase()}</h1>
      <div className="layout-2">
        <div className="stack">
          <section className="card">
            <h2>Package snapshot (frozen at confirmation)</h2>
            <p className="small muted">
              Catalog changes made after {orderDate(summary.placedUtc)} do not change this order. Snapshot version {snapshot.snapshotVersion}.
            </p>
            <div className="table-wrap" role="region" aria-label="Snapshot of purchased package" tabIndex={0}>
              <table>
                <caption className="visually-hidden">Snapshot of purchased package</caption>
                <thead>
                  <tr>
                    <th scope="col">Part</th>
                    <th scope="col">Detail</th>
                    <th scope="col">Tier</th>
                    <th scope="col">Price</th>
                  </tr>
                </thead>
                <tbody>
                  {snapshot.lines.map((l) => (
                    <SnapshotRows key={l.lineId} line={l} many={many} />
                  ))}
                </tbody>
              </table>
            </div>
          </section>
          <section className="card">
            <h2>Included items and quantities</h2>
            <div className="table-wrap" role="region" aria-label="Items and quantities as purchased" tabIndex={0}>
              <table>
                <caption className="visually-hidden">Items and quantities as purchased</caption>
                <thead>
                  <tr>
                    <th scope="col">Part and area</th>
                    <th scope="col">Catalog item</th>
                    <th scope="col" className="num">Quantity</th>
                  </tr>
                </thead>
                <tbody>
                  {items.map((i, n) => (
                    <tr key={n}>
                      <th scope="row">{many ? `${i.line.packageName} - ` : ''}{i.part}: {i.scope}</th>
                      <td>{i.item}</td>
                      <td className="num">{i.qty}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </section>
          <section className="card">
            <h2>Service</h2>
            {dated.length === 0 ? (
              <p>Your service date is still to be scheduled.</p>
            ) : (
              <ul>
                {dated.map((l) => (
                  <li key={l.lineId}>{l.description}: {orderDate(l.serviceDate!)}{l.homeLabel ? ` (${l.homeLabel})` : ''}</li>
                ))}
              </ul>
            )}
          </section>
          {order.requests.length > 0 && (
            <section className="card" aria-label="Change requests">
              <h2>Change requests</h2>
              <ul>
                {order.requests.map((r) => (
                  <li key={r.id}>
                    {r.number}: {r.type === 'CANCEL' ? 'Cancellation' : 'Change'} ({r.status.toLowerCase()}) - {r.reason}
                  </li>
                ))}
              </ul>
            </section>
          )}
        </div>
        <aside className="card">
          <h2>Total paid</h2>
          <p className="price">{usd(order.total.minor)}</p>
          <p className="small">
            {order.payMode === 'INSTALLMENTS'
              ? `Installments (${order.installmentCount}): ${usd(order.amountPaidNow.minor)} paid on ${orderDate(summary.placedUtc)}`
              : `Paid in full on ${orderDate(summary.placedUtc)}`}
          </p>
          <Link className="btn" to={`/orders/${summary.id}/change-request`}>Request change or cancel</Link>
        </aside>
      </div>
    </section>
  );
}
