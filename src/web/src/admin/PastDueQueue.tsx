import { call, type Money, type Result } from './operationsApi';
import { stateShell, usePage } from './operationsShell';
import { formatMoney } from '../pages/Packages';

export interface PastDueRowData {
  id: string;
  orderNumber: string;
  customer: string;
  sequence: number;
  installmentCount: number;
  amount: Money;
  daysLate: number;
  customerEmailed: boolean;
  locationName: string | null;
}

export interface PastDueData {
  scope: string;
  locationScoped: boolean;
  items: PastDueRowData[];
}

export interface PastDueApi {
  list: () => Promise<Result<PastDueData>>;
}

export const defaultApi: PastDueApi = {
  list: () => call<PastDueData>('GET', '/api/v1/staff/installments/past-due'),
};

/** SCR-046 Past-due installments (states: default, empty, loading, forbidden/error). AC-112: failed installments of the staff member's locations; orders are never auto-cancelled. */
export function PastDueQueue({ api = defaultApi }: { api?: PastDueApi }) {
  const [state] = usePage(() => api.list(), 'q');
  const shell = stateShell(state, 'Past-due installments', 'Loading past-due installments...');
  if (shell) return shell;
  if (state.kind !== 'ok') return null;
  const { scope, locationScoped, items } = state.value;

  return (
    <section data-state={items.length === 0 ? 'empty' : 'default'} aria-label={`Past-due installments: ${items.length === 0 ? 'empty' : 'default'} state`}>
      <h1>Past-due installments</h1>
      {items.length === 0 ? (
        <div className="empty">
          <h2>Nothing past due</h2>
          <p className="muted">All installments are current.</p>
        </div>
      ) : (
        <>
          <div className="row between card flat" style={{ marginBottom: '1rem' }}>
            <span className="small">Scope: <strong>{scope}</strong></span>
            {locationScoped && <span className="tag">Location-scoped</span>}
          </div>
          <div className="table-wrap" role="region" aria-label="Past due" tabIndex={0}>
            <table>
              <caption>Past due</caption>
              <thead>
                <tr>
                  <th scope="col">Order</th>
                  <th scope="col">Customer</th>
                  <th scope="col">Installment</th>
                  <th scope="col">Amount</th>
                  <th scope="col">Days late</th>
                  <th scope="col">Customer emailed</th>
                </tr>
              </thead>
              <tbody>
                {items.map((i) => (
                  <tr key={i.id}>
                    <td>{i.orderNumber}</td>
                    <td>{i.customer}</td>
                    <td>{i.sequence} of {i.installmentCount}</td>
                    <td>{formatMoney(i.amount.minor)}</td>
                    <td>{i.daysLate}</td>
                    <td>{i.customerEmailed ? 'Yes' : 'No'}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <p className="muted small">Orders are never auto-cancelled for a failed charge.</p>
        </>
      )}
    </section>
  );
}
