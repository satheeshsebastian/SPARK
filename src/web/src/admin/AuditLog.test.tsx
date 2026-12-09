import { fireEvent, render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { AuditLog, defaultApi, stamp, type AuditApi, type AuditEntryDto } from './AuditLog';
import { STAFF_SESSION_KEY } from './StaffSignIn';

afterEach(() => {
  vi.unstubAllGlobals();
  sessionStorage.clear();
});

const entries: AuditEntryDto[] = [
  { id: '1', at: '2026-12-08T14:05:00Z', actor: 'Alex Chen', area: 'PRICING', action: 'Discount cap', before: 'v2; Discount cap: 15%', after: 'v3 (eff. 2026-12-08); Discount cap: 20%' },
  { id: '2', at: '2026-12-08T13:40:00Z', actor: 'Maria Lopez', area: 'REFUND', action: 'Refund SP-10440 line 2', before: '', after: '$520.00' },
];

const makeApi = (over: Partial<AuditApi> = {}): AuditApi => ({
  load: vi.fn().mockResolvedValue({ kind: 'ok', value: entries }),
  ...over,
});

const show = (api: AuditApi) => render(<MemoryRouter><AuditLog api={api} /></MemoryRouter>);

describe('AuditLog (SCR-060)', () => {
  it('shows the loading state first', () => {
    show(makeApi({ load: () => new Promise(() => {}) }));
    expect(screen.getByRole('status')).toHaveAttribute('aria-busy', 'true');
    expect(screen.getByText('Loading audit log...')).toBeInTheDocument();
  });

  it('shows actor, time, action and before and after values (AC-089)', async () => {
    show(makeApi());
    expect(await screen.findByRole('heading', { name: 'Audit log' })).toBeInTheDocument();
    expect(screen.getByRole('row', { name: /Dec 8, 14:05 Alex Chen Discount cap v2; Discount cap: 15% v3 \(eff\. 2026-12-08\); Discount cap: 20%/ })).toBeInTheDocument();
    expect(screen.getByRole('row', { name: /Dec 8, 13:40 Maria Lopez Refund SP-10440 line 2 - \$520\.00/ })).toBeInTheDocument();
  });

  it('shows the empty state with the filters kept', async () => {
    show(makeApi({ load: vi.fn().mockResolvedValue({ kind: 'ok', value: [] }) }));
    expect(await screen.findByText('No entries for these filters')).toBeInTheDocument();
    expect(screen.getByText('Change the actor or date filter.')).toBeInTheDocument();
    expect(screen.getByLabelText('Actor')).toBeInTheDocument();
  });

  it('shows the forbidden state', async () => {
    show(makeApi({ load: vi.fn().mockResolvedValue({ kind: 'forbidden' }) }));
    expect(await screen.findByText('Not permitted (403)')).toBeInTheDocument();
    expect(screen.getByText('Only admins can read the audit log.')).toBeInTheDocument();
  });

  it('shows sign-in and error states', async () => {
    const a = show(makeApi({ load: vi.fn().mockResolvedValue({ kind: 'unauthenticated' }) }));
    expect(await screen.findByRole('link', { name: 'Staff sign-in' })).toBeInTheDocument();
    a.unmount();
    show(makeApi({ load: vi.fn().mockRejectedValue(new Error('x')) }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Could not load the audit log.');
  });

  it('reloads with the actor and date filters', async () => {
    const api = makeApi();
    show(api);
    await userEvent.type(await screen.findByLabelText('Actor'), 'alex');
    fireEvent.change(screen.getByLabelText('From'), { target: { value: '2026-12-01' } });
    fireEvent.change(screen.getByLabelText('To'), { target: { value: '2026-12-31' } });
    await userEvent.click(screen.getByRole('button', { name: 'Filter' }));
    await screen.findByRole('table');
    expect(api.load).toHaveBeenLastCalledWith({ actor: 'alex', from: '2026-12-01', to: '2026-12-31' });
  });

  it('shows an error when reloading fails', async () => {
    const load = vi.fn().mockResolvedValueOnce({ kind: 'ok', value: entries }).mockRejectedValueOnce(new Error('x'));
    show(makeApi({ load }));
    await userEvent.click(await screen.findByRole('button', { name: 'Filter' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Could not load the audit log.');
  });

  it('formats time in UTC and tolerates a bad value', () => {
    expect(stamp('2026-12-08T09:05:00Z')).toBe('Dec 8, 09:05');
    expect(stamp('nope')).toBe('nope');
  });
});

describe('defaultApi', () => {
  const stub = (status: number, body: unknown) =>
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ status, json: () => Promise.resolve(body) }));
  const signIn = () => sessionStorage.setItem(STAFF_SESSION_KEY, JSON.stringify({ accessToken: 't' }));
  const none = { actor: '', from: '', to: '' };

  it('is unauthenticated without a session', async () => {
    expect(await defaultApi.load(none)).toEqual({ kind: 'unauthenticated' });
  });

  it('loads entries, sending only the filters that are set', async () => {
    signIn();
    stub(200, { entries });
    expect(await defaultApi.load(none)).toEqual({ kind: 'ok', value: entries });
    expect(fetch).toHaveBeenLastCalledWith('/api/v1/admin/audit', expect.anything());
    await defaultApi.load({ actor: ' alex ', from: '2026-12-01', to: '2026-12-31' });
    expect(fetch).toHaveBeenLastCalledWith('/api/v1/admin/audit?actor=alex&from=2026-12-01&to=2026-12-31', expect.anything());
  });

  it('maps statuses', async () => {
    signIn();
    stub(403, {});
    expect(await defaultApi.load(none)).toEqual({ kind: 'forbidden' });
    stub(401, {});
    expect(await defaultApi.load(none)).toEqual({ kind: 'unauthenticated' });
    stub(500, {});
    await expect(defaultApi.load(none)).rejects.toThrow();
  });
});
