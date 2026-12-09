import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { UnauthorizedError } from './Profile';
import { Loyalty, defaultLoyaltyApi, type LoyaltyApi, type LoyaltyData } from './Loyalty';

const rewards = [
  { id: 'REWARD_25', name: '$25 off your next order', points: 500 },
  { id: 'REWARD_60', name: '$60 off your next order', points: 1200 },
];
const rates = [
  { tierCode: 'ESSENTIAL', earnRate: 1 },
  { tierCode: 'SIGNATURE', earnRate: 1.5 },
  { tierCode: 'PREMIUM', earnRate: 2 },
];

function data(over: Partial<LoyaltyData> = {}): LoyaltyData {
  return {
    balance: 1240,
    rates,
    rewards,
    activity: [
      { id: '1', kind: 'EARN', points: 640, orderRef: 'SP-10311', description: 'Earned: Fall 2026 (Signature)', at: '2026-09-20T10:00:00Z' },
      { id: '2', kind: 'REDEEM', points: -500, orderRef: 'SP-10190', description: 'Redeemed: $25 reward', at: '2026-07-03T10:00:00Z' },
      { id: '3', kind: 'RESTORE', points: 120, orderRef: 'SP-10102', description: 'Restored: refund on a cancelled line', at: '2026-07-01T10:00:00Z' },
    ],
    ...over,
  };
}

function api(over: Partial<LoyaltyApi> = {}): LoyaltyApi {
  return {
    load: vi.fn(() => Promise.resolve(data())),
    redeem: vi.fn(() => Promise.resolve({ status: 'ok' as const, balance: 740 })),
    ...over,
  };
}

function setup(a: LoyaltyApi) {
  render(
    <MemoryRouter initialEntries={['/loyalty']}>
      <Routes>
        <Route path="/loyalty" element={<Loyalty api={a} />} />
        <Route path="/signin" element={<h1>Sign in page</h1>} />
        <Route path="/plan-builder" element={<h1>Plan builder page</h1>} />
      </Routes>
    </MemoryRouter>,
  );
}

afterEach(() => {
  vi.unstubAllGlobals();
  sessionStorage.clear();
});

describe('Loyalty (SCR-031)', () => {
  it('shows a loading state first', () => {
    setup(api({ load: () => new Promise(() => {}) }));
    expect(screen.getByRole('status')).toHaveAttribute('aria-busy', 'true');
    expect(screen.getByText('Loading points...')).toBeInTheDocument();
  });

  it('shows the balance, tier earn rates and dated activity (AC-053, AC-054)', async () => {
    setup(api());
    expect(await screen.findByRole('heading', { name: 'Loyalty points', level: 1 })).toBeInTheDocument();
    expect(screen.getByText('1,240')).toBeInTheDocument();
    expect(screen.getByText('Essential: 1 pt per $')).toBeInTheDocument();
    expect(screen.getByText('Signature: 1.5 pts per $')).toBeInTheDocument();
    expect(screen.getByText('Premium: 2 pts per $')).toBeInTheDocument();
    const table = screen.getByRole('table', { name: 'Points activity' });
    const rows = within(table).getAllByRole('row');
    expect(rows).toHaveLength(4);
    expect(within(rows[1]).getByText('Sep 20, 2026')).toBeInTheDocument();
    expect(within(rows[1]).getByText('+640')).toBeInTheDocument();
    expect(within(rows[2]).getByText('-500')).toBeInTheDocument();
    expect(within(rows[2]).getByText('SP-10190')).toBeInTheDocument();
    expect(within(rows[3]).getByText('+120')).toBeInTheDocument();
  });

  it('shows the empty state with a way to build a plan', async () => {
    setup(api({ load: () => Promise.resolve(data({ balance: 0, activity: [] })) }));
    expect(await screen.findByRole('heading', { name: 'No points yet' })).toBeInTheDocument();
    await userEvent.click(screen.getByRole('link', { name: 'Build a plan' }));
    expect(screen.getByRole('heading', { name: 'Plan builder page' })).toBeInTheDocument();
  });

  it('shows the error state and retries', async () => {
    const load = vi.fn().mockRejectedValueOnce(new Error('boom')).mockResolvedValue(data());
    setup(api({ load }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Points could not be loaded.');
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }));
    expect(await screen.findByText('1,240')).toBeInTheDocument();
    expect(load).toHaveBeenCalledTimes(2);
  });

  it('sends a signed-out customer to sign in', async () => {
    setup(api({ load: () => Promise.reject(new UnauthorizedError()) }));
    expect(await screen.findByRole('heading', { name: 'Sign in page' })).toBeInTheDocument();
  });

  it('redeems the chosen reward and announces the new balance (AC-051)', async () => {
    const a = api();
    setup(a);
    await userEvent.selectOptions(await screen.findByLabelText('Reward'), 'REWARD_60');
    await userEvent.click(screen.getByRole('button', { name: 'Redeem' }));
    expect(a.redeem).toHaveBeenCalledWith('REWARD_60');
    expect(await screen.findByRole('status')).toHaveTextContent('Reward applied to your account: balance is now 740 pts.');
    await waitFor(() => expect(a.load).toHaveBeenCalledTimes(2));
  });

  it('lists the rewards with their point cost', async () => {
    setup(api());
    const select = await screen.findByLabelText('Reward');
    expect(within(select).getByRole('option', { name: '$25 off your next order (500 pts)' })).toBeInTheDocument();
    expect(within(select).getByRole('option', { name: '$60 off your next order (1,200 pts)' })).toBeInTheDocument();
  });

  it('shows the reason when a redemption is refused', async () => {
    setup(api({ redeem: () => Promise.resolve({ status: 'rejected', message: 'You do not have enough points for that reward.' }) }));
    await userEvent.click(await screen.findByRole('button', { name: 'Redeem' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('You do not have enough points');
  });

  it('shows a generic message when redemption fails unexpectedly', async () => {
    setup(api({ redeem: () => Promise.reject(new Error('net')) }));
    await userEvent.click(await screen.findByRole('button', { name: 'Redeem' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('We could not redeem that reward. Try again.');
  });

  it('sends the customer to sign in when the session ends during redemption', async () => {
    setup(api({ redeem: () => Promise.reject(new UnauthorizedError()) }));
    await userEvent.click(await screen.findByRole('button', { name: 'Redeem' }));
    expect(await screen.findByRole('heading', { name: 'Sign in page' })).toBeInTheDocument();
  });
});

describe('defaultLoyaltyApi', () => {
  const ok = (body: unknown) => ({ ok: true, status: 200, json: () => Promise.resolve(body) });

  it('loads balance and rewards with the customer credential', async () => {
    sessionStorage.setItem('spark.session', JSON.stringify({ refreshToken: 'tok' }));
    const fetchMock = vi.fn((...args: [string, RequestInit?]) =>
      Promise.resolve(args[0].endsWith('/rewards') ? ok({ rewards }) : ok({ balance: 5, rates, activity: [] })));
    vi.stubGlobal('fetch', fetchMock);
    const d = await defaultLoyaltyApi.load();
    expect(d.balance).toBe(5);
    expect(d.rewards).toHaveLength(2);
    expect((fetchMock.mock.calls[0][1] as RequestInit).headers).toMatchObject({ Authorization: 'Bearer tok' });
  });

  it('maps 401 to UnauthorizedError and other failures to an error', async () => {
    vi.stubGlobal('fetch', vi.fn(() => Promise.resolve({ ok: false, status: 401, json: () => Promise.resolve({}) })));
    await expect(defaultLoyaltyApi.load()).rejects.toBeInstanceOf(UnauthorizedError);
    vi.stubGlobal('fetch', vi.fn(() => Promise.resolve({ ok: false, status: 500, json: () => Promise.resolve({}) })));
    await expect(defaultLoyaltyApi.load()).rejects.toThrow('Could not load loyalty');
  });

  it('posts a redemption and maps success, refusal and 401', async () => {
    const f = vi.fn(() => Promise.resolve(ok({ balance: 740 })));
    vi.stubGlobal('fetch', f);
    expect(await defaultLoyaltyApi.redeem('REWARD_25')).toEqual({ status: 'ok', balance: 740 });
    const body = JSON.parse(((f.mock.calls[0] as unknown[])[1] as RequestInit).body as string) as { rewardId: string; orderRef: string };
    expect(body.rewardId).toBe('REWARD_25');
    expect(body.orderRef.length).toBeLessThanOrEqual(64);

    vi.stubGlobal('fetch', vi.fn(() => Promise.resolve({ ok: false, status: 422, json: () => Promise.resolve({ message: 'Not enough' }) })));
    expect(await defaultLoyaltyApi.redeem('REWARD_25')).toEqual({ status: 'rejected', message: 'Not enough' });
    vi.stubGlobal('fetch', vi.fn(() => Promise.resolve({ ok: false, status: 401, json: () => Promise.resolve({}) })));
    await expect(defaultLoyaltyApi.redeem('REWARD_25')).rejects.toBeInstanceOf(UnauthorizedError);
  });
});
