import { useEffect, useState } from 'react';

/** Shape of GET /api/v1/health (contract: platform v1). */
export interface HealthResponse {
  status: string;
  checks: Record<string, string>;
  durationsMs?: Record<string, number>;
  version?: string;
}

export type HealthFetcher = () => Promise<HealthResponse>;

/** 200 and 503 both carry the health body; anything else (network error, bad body) is treated as unreachable. */
export const fetchHealth: HealthFetcher = async () => {
  const res = await fetch('/api/v1/health', { headers: { Accept: 'application/json' } });
  if (res.status !== 200 && res.status !== 503) throw new Error(`Unexpected status ${res.status}`);
  const body = (await res.json()) as HealthResponse;
  if (!body || typeof body.status !== 'string' || typeof body.checks !== 'object') throw new Error('Invalid health body');
  return body;
};

type State = { kind: 'loading' } | { kind: 'loaded'; health: HealthResponse } | { kind: 'unreachable' };

export function SystemStatus({ fetcher = fetchHealth }: { fetcher?: HealthFetcher }) {
  const [state, setState] = useState<State>({ kind: 'loading' });

  useEffect(() => {
    let cancelled = false;
    fetcher()
      .then((health) => !cancelled && setState({ kind: 'loaded', health }))
      .catch(() => !cancelled && setState({ kind: 'unreachable' }));
    return () => {
      cancelled = true;
    };
  }, [fetcher]);

  if (state.kind === 'loading') {
    return (
      <section data-state="loading" aria-label="System status: loading state">
        <div role="status" aria-live="polite" aria-busy="true">
          <p className="muted">Loading health checks...</p>
          <div className="skeleton" style={{ height: 28, width: '60%' }} />
          <div className="skeleton" style={{ height: 120 }} />
          <div className="skeleton" style={{ height: 18, width: '80%' }} />
          <div className="skeleton" style={{ height: 18, width: '50%' }} />
        </div>
      </section>
    );
  }

  const apiReachable = state.kind === 'loaded';
  const sql = state.kind === 'loaded' ? state.health.checks.sqlServer : undefined;
  const sqlOk = sql === 'ok';
  const degraded = state.kind === 'unreachable' || state.health.status !== 'ok' || !sqlOk;
  const ms = state.kind === 'loaded' ? state.health.durationsMs?.sqlServer : undefined;
  const version = state.kind === 'loaded' ? state.health.version : undefined;

  const apiDetail = !apiReachable ? 'Unreachable' : version ? `Build ${version}` : 'Running';
  const sqlDetail = !apiReachable
    ? 'Unknown (API unreachable)'
    : sqlOk
      ? ms !== undefined ? `Connection check ${ms} ms` : 'Connected'
      : ms !== undefined ? `Check failed after ${ms} ms` : 'Check failed';

  const table = (
    <div className="table-wrap" role="region" aria-label="Health checks" tabIndex={0}>
      <table>
        <caption>Health checks</caption>
        <thead>
          <tr>
            <th scope="col">Component</th>
            <th scope="col">Status</th>
            <th scope="col">Detail</th>
          </tr>
        </thead>
        <tbody>
          <tr>
            <td>API (.NET)</td>
            <td><span className={`tag ${apiReachable ? 'success' : 'danger'}`}>{apiReachable ? 'ok' : 'failing'}</span></td>
            <td>{apiDetail}</td>
          </tr>
          <tr>
            <td>SQL Server</td>
            <td><span className={`tag ${sqlOk ? 'success' : 'danger'}`}>{sqlOk ? 'ok' : 'failing'}</span></td>
            <td>{sqlDetail}</td>
          </tr>
        </tbody>
      </table>
    </div>
  );

  if (degraded) {
    return (
      <section data-state="degraded" aria-label="System status: degraded state">
        <h1>System status</h1>
        <div className="alert error" role="alert">
          <strong>Degraded:</strong> SQL Server connectivity check failed. Checkout is paused until it recovers.
        </div>
        {table}
      </section>
    );
  }

  return (
    <section data-state="default" aria-label="System status: default state">
      <h1>System status</h1>
      <p className="muted">Result of <code>GET /api/v1/health</code>.</p>
      {table}
    </section>
  );
}
