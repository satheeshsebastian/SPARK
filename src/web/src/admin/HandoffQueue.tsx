import { call, type Result } from './operationsApi';
import { stateShell, usePage } from './operationsShell';

export interface HandoffQueueItem {
  id: string;
  reference: string;
  customer: string;
  reason: string;
  reasonLabel: string;
  summary: string;
  locationName: string | null;
  createdUtc: string;
}

export interface HandoffQueueData {
  scope: string;
  locationScoped: boolean;
  items: HandoffQueueItem[];
}

export interface HandoffQueueApi {
  list: () => Promise<Result<HandoffQueueData>>;
}

export const defaultApi: HandoffQueueApi = {
  list: () => call<HandoffQueueData>('GET', '/api/v1/staff/assistant-handoffs'),
};

/** How long a hand-off has waited, in words: minutes under an hour, hours under a day, then days. */
export function age(createdUtc: string, now: number = Date.now()): string {
  const minutes = Math.max(0, Math.floor((now - new Date(createdUtc).getTime()) / 60000));
  if (minutes < 60) return `${Math.max(1, minutes)} min`;
  if (minutes < 1440) return `${Math.floor(minutes / 60)} h`;
  return `${Math.floor(minutes / 1440)} d`;
}

/** SCR-045 Assistant hand-off queue (states: default, empty, loading, forbidden/error). AC-085: staff see the conversations of their locations with a summary. */
export function HandoffQueue({ api = defaultApi }: { api?: HandoffQueueApi }) {
  const [state] = usePage(() => api.list(), 'q');
  const shell = stateShell(state, 'Assistant hand-offs', 'Loading hand-offs...');
  if (shell) return shell;
  if (state.kind !== 'ok') return null;
  const { scope, locationScoped, items } = state.value;

  return (
    <section data-state={items.length === 0 ? 'empty' : 'default'} aria-label={`Assistant hand-off queue: ${items.length === 0 ? 'empty' : 'default'} state`}>
      <h1>Assistant hand-offs</h1>
      {items.length === 0 ? (
        <div className="empty">
          <h2>No hand-offs waiting</h2>
          <p className="muted">Customer chats that need a person appear here with a summary.</p>
        </div>
      ) : (
        <>
          <div className="row between card flat" style={{ marginBottom: '1rem' }}>
            <span className="small">Scope: <strong>{scope}</strong></span>
            {locationScoped && <span className="tag">Location-scoped</span>}
          </div>
          <div className="table-wrap" role="region" aria-label="Queue" tabIndex={0}>
            <table>
              <caption>Queue</caption>
              <thead>
                <tr>
                  <th scope="col">Ref</th>
                  <th scope="col">Customer</th>
                  <th scope="col">Reason</th>
                  <th scope="col">Summary</th>
                  <th scope="col">Age</th>
                </tr>
              </thead>
              <tbody>
                {items.map((h) => (
                  <tr key={h.id}>
                    <td>{h.reference}</td>
                    <td>{h.customer}</td>
                    <td>{h.reasonLabel}</td>
                    <td>{h.summary}</td>
                    <td>{age(h.createdUtc)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </>
      )}
    </section>
  );
}
