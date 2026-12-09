import { useCallback, useEffect, useRef, useState, type FormEvent } from 'react';
import { Link, Navigate } from 'react-router-dom';
import { LoadingState, UnauthorizedError, authHeaders } from './Profile';

export interface LoyaltyActivity {
  id: string;
  kind: 'EARN' | 'REDEEM' | 'REVERSAL' | 'RESTORE';
  points: number;
  orderRef: string;
  description: string;
  at: string;
}

export interface LoyaltyReward {
  id: string;
  name: string;
  points: number;
}

export interface LoyaltyData {
  balance: number;
  rates: { tierCode: string; earnRate: number }[];
  activity: LoyaltyActivity[];
  rewards: LoyaltyReward[];
}

export type RedeemOutcome = { status: 'ok'; balance: number } | { status: 'rejected'; message: string };

export interface LoyaltyApi {
  load: () => Promise<LoyaltyData>;
  redeem: (rewardId: string) => Promise<RedeemOutcome>;
}

const newOrderRef = () => `NEXT-${globalThis.crypto?.randomUUID?.() ?? `${Date.now()}`}`.slice(0, 64);

export const defaultLoyaltyApi: LoyaltyApi = {
  async load() {
    const [me, rw] = await Promise.all([
      fetch('/api/v1/me/loyalty', { headers: authHeaders() }),
      fetch('/api/v1/me/loyalty/rewards', { headers: authHeaders() }),
    ]);
    if (me.status === 401 || rw.status === 401) throw new UnauthorizedError();
    if (!me.ok || !rw.ok) throw new Error('Could not load loyalty');
    const m = (await me.json()) as Omit<LoyaltyData, 'rewards'>;
    const r = (await rw.json()) as { rewards: LoyaltyReward[] };
    return { ...m, rewards: r.rewards };
  },
  async redeem(rewardId) {
    const res = await fetch('/api/v1/me/loyalty/redeem', {
      method: 'POST',
      headers: authHeaders({ 'Content-Type': 'application/json' }),
      body: JSON.stringify({ orderRef: newOrderRef(), rewardId }),
    });
    if (res.status === 401) throw new UnauthorizedError();
    if (res.ok) return { status: 'ok', balance: ((await res.json()) as { balance: number }).balance };
    const b = (await res.json().catch(() => ({}))) as { message?: string };
    return { status: 'rejected', message: b.message ?? 'We could not redeem that reward.' };
  },
};

const num = (n: number) => n.toLocaleString('en-US');
const signed = (n: number) => `${n > 0 ? '+' : n < 0 ? '-' : ''}${num(Math.abs(n))}`;
const date = (iso: string) => new Date(iso).toLocaleDateString('en-US', { month: 'short', day: 'numeric', year: 'numeric', timeZone: 'UTC' });
const tierName = (code: string) => code.charAt(0) + code.slice(1).toLowerCase();

type State = { view: 'loading' } | { view: 'default'; data: LoyaltyData } | { view: 'empty'; data: LoyaltyData } | { view: 'error' } | { view: 'signedOut' };

function rewardLabel(r: LoyaltyReward) {
  return `${r.name} (${num(r.points)} pts)`;
}

/** SCR-031 Loyalty points: balance, earn rates by tier, redeem and dated activity (states: default, empty, loading, error). AC-050..AC-054. */
export function Loyalty({ api = defaultLoyaltyApi }: { api?: LoyaltyApi }) {
  const [state, setState] = useState<State>({ view: 'loading' });
  const [attempt, setAttempt] = useState(0);
  const [reward, setReward] = useState('');
  const [busy, setBusy] = useState(false);
  const [notice, setNotice] = useState<{ kind: 'success' | 'error'; text: string } | null>(null);
  const noticeRef = useRef<HTMLDivElement>(null);

  const load = useCallback(() => {
    let cancelled = false;
    api.load().then(
      (data) => {
        if (cancelled) return;
        setReward((r) => r || data.rewards[0]?.id || '');
        setState({ view: data.activity.length === 0 ? 'empty' : 'default', data });
      },
      (e: unknown) => {
        if (!cancelled) setState(e instanceof UnauthorizedError ? { view: 'signedOut' } : { view: 'error' });
      },
    );
    return () => {
      cancelled = true;
    };
  }, [api]);

  useEffect(() => load(), [load, attempt]);

  useEffect(() => {
    if (notice) noticeRef.current?.focus();
  }, [notice]);

  const retry = () => {
    setState({ view: 'loading' });
    setAttempt((n) => n + 1);
  };

  async function onRedeem(e: FormEvent) {
    e.preventDefault();
    if (busy || !reward) return;
    setBusy(true);
    setNotice(null);
    try {
      const r = await api.redeem(reward);
      if (r.status === 'ok') {
        setNotice({ kind: 'success', text: `Reward applied to your account: balance is now ${num(r.balance)} pts.` });
        setAttempt((n) => n + 1);
      } else setNotice({ kind: 'error', text: r.message });
    } catch (err) {
      if (err instanceof UnauthorizedError) setState({ view: 'signedOut' });
      else setNotice({ kind: 'error', text: 'We could not redeem that reward. Try again.' });
    } finally {
      setBusy(false);
    }
  }

  if (state.view === 'signedOut') return <Navigate to="/signin" replace />;
  if (state.view === 'loading') return <LoadingState label="Loyalty points: loading state" text="Loading points..." />;
  if (state.view === 'error')
    return (
      <section aria-label="Loyalty points: error state">
        <div className="alert error" role="alert">
          <div>
            <strong>Something went wrong.</strong> Points could not be loaded.
            <p style={{ margin: '.5rem 0 0' }}>
              <button type="button" className="btn small secondary" onClick={retry}>Try again</button>
            </p>
          </div>
        </div>
      </section>
    );

  const { data } = state;
  if (state.view === 'empty')
    return (
      <section aria-label="Loyalty points: empty state">
        <h1>Loyalty points</h1>
        <div className="empty">
          <h2>No points yet</h2>
          <p className="muted">You earn points on every completed service. Higher tiers earn more.</p>
          <Link className="btn" to="/plan-builder">Build a plan</Link>
        </div>
      </section>
    );

  return (
    <section aria-label="Loyalty points: default state">
      <h1>Loyalty points</h1>
      <div className="grid cols-3">
        <section className="card accent" aria-label="Balance">
          <h2>Balance</h2>
          <p className="kpi">{num(data.balance)}</p>
          <p className="muted small">pts</p>
        </section>
        <section className="card accent" aria-label="Earn rates">
          <h2>Earn rates</h2>
          <ul className="small">
            {data.rates.map((r) => (
              <li key={r.tierCode}>{tierName(r.tierCode)}: {r.earnRate} {r.earnRate === 1 ? 'pt' : 'pts'} per $</li>
            ))}
          </ul>
          <p className="muted small">Points are credited when service is complete.</p>
        </section>
        <section className="card accent" aria-label="Redeem">
          <h2>Redeem</h2>
          <form onSubmit={onRedeem}>
            <div className="field">
              <label htmlFor="rw">Reward</label>
              <select id="rw" value={reward} onChange={(e) => setReward(e.target.value)}>
                {data.rewards.map((r) => (
                  <option key={r.id} value={r.id}>{rewardLabel(r)}</option>
                ))}
              </select>
            </div>
            <button className="btn" type="submit" disabled={busy || !reward}>Redeem</button>
          </form>
          {notice && (
            <div ref={noticeRef} tabIndex={-1}>
              <div className={`alert ${notice.kind}`} role={notice.kind === 'error' ? 'alert' : 'status'}>{notice.text}</div>
            </div>
          )}
        </section>
      </div>
      <h2 style={{ marginTop: '2rem' }}>Activity</h2>
      <div className="table-wrap" role="region" aria-label="Points activity" tabIndex={0}>
        <table>
          <caption>Points activity</caption>
          <thead>
            <tr>
              <th scope="col">Date</th>
              <th scope="col">Activity</th>
              <th scope="col">Order</th>
              <th scope="col" className="num">Points</th>
            </tr>
          </thead>
          <tbody>
            {data.activity.map((a) => (
              <tr key={a.id}>
                <td>{date(a.at)}</td>
                <td>{a.description}</td>
                <td>{a.orderRef.startsWith('NEXT-') ? 'Next order' : a.orderRef}</td>
                <td className="num">{signed(a.points)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <nav className="next-panel" aria-label="Next steps in the flow">
        <ul><li><Link to="/plan-builder">Price summary and discounts</Link></li></ul>
      </nav>
    </section>
  );
}
