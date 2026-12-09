import { useState, type FormEvent } from 'react';
import { call, dollars, type Result, type SpecialtyDto } from './operationsApi';
import { stateShell, usePage } from './operationsShell';

export interface SpecialtyApi {
  list: () => Promise<Result<SpecialtyDto[]>>;
  quote: (id: string, amountMinor: number) => Promise<Result<SpecialtyDto>>;
}

export const defaultApi: SpecialtyApi = {
  list: async () => {
    const r = await call<{ items: SpecialtyDto[] }>('GET', '/api/v1/staff/specialty-requests');
    return r.kind === 'ok' ? { kind: 'ok', value: r.value.items } : r;
  },
  quote: (id, amountMinor) => call('POST', `/api/v1/staff/specialty-requests/${encodeURIComponent(id)}/quote`, { amountMinor }),
};

/** SCR-043 Specialty quote queue (states: default, empty, loading, forbidden/error). */
export function SpecialtyQueue({ api = defaultApi }: { api?: SpecialtyApi }) {
  const [state, reload] = usePage(() => api.list(), 'q');
  const [amounts, setAmounts] = useState<Record<string, string>>({});
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [failure, setFailure] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const shell = stateShell(state, 'Specialty quote requests', 'Loading requests...');
  if (shell) return shell;
  if (state.kind !== 'ok') return null;
  const items = state.value;

  const send = async (e: FormEvent, r: SpecialtyDto) => {
    e.preventDefault();
    setFailure(null);
    const n = Number(amounts[r.id] ?? '');
    if (!Number.isFinite(n) || n <= 0) {
      setErrors({ ...errors, [r.id]: 'Enter a quote amount greater than zero.' });
      return;
    }
    setErrors({ ...errors, [r.id]: '' });
    setBusy(true);
    try {
      const res = await api.quote(r.id, Math.round(n * 100));
      if (res.kind === 'ok') await reload();
      else if (res.kind === 'invalid') setErrors({ ...errors, [r.id]: res.errors.amount ?? 'Check the quote amount.' });
      else setFailure(res.kind === 'forbidden' ? 'Not permitted. You cannot quote requests for this location.' : 'We could not send the quote. Please try again.');
    } catch {
      setFailure('We could not send the quote. Please try again.');
    } finally {
      setBusy(false);
    }
  };

  return (
    <section data-state={items.length === 0 ? 'empty' : 'default'} aria-label={`Specialty quote requests: ${items.length === 0 ? 'empty' : 'default'} state`}>
      <h1>Specialty quote requests</h1>
      {failure && <div className="alert error" role="alert">{failure}</div>}
      {items.length === 0 ? (
        <div className="empty">
          <h2>No open requests</h2>
          <p className="muted">New requests appear when customers flag a custom quote.</p>
        </div>
      ) : (
        <div className="table-wrap" role="region" aria-label="Specialty quote requests" tabIndex={0}>
          <table>
            <caption>Specialty quote requests</caption>
            <thead>
              <tr>
                <th scope="col">Request</th>
                <th scope="col">Customer</th>
                <th scope="col">What</th>
                <th scope="col">Status</th>
                <th scope="col">Quote</th>
              </tr>
            </thead>
            <tbody>
              {items.map((r) => (
                <tr key={r.id}>
                  <td>{r.reference}</td>
                  <td>{r.customer}</td>
                  <td>{r.what}<br /><span className="muted small">{r.detail}</span></td>
                  <td>
                    {r.status === 'QUOTED'
                      ? <span className="tag success">Quoted {dollars(r.quote)}</span>
                      : <span className="tag warning">Needs quote</span>}
                  </td>
                  <td>
                    {r.status === 'NEEDS_QUOTE' && (
                      <form onSubmit={(e) => send(e, r)} noValidate>
                        <label className="visually-hidden" htmlFor={`q-${r.id}`}>Quote amount</label>
                        <input id={`q-${r.id}`} type="number" min={0} step="0.01" placeholder="Quote amount" value={amounts[r.id] ?? ''}
                          onChange={(e) => setAmounts({ ...amounts, [r.id]: e.target.value })} aria-invalid={errors[r.id] ? true : undefined} />
                        {errors[r.id] && <span className="error-text">{errors[r.id]}</span>}
                        <button className="btn" type="submit" disabled={busy}>Send quote</button>
                      </form>
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  );
}
