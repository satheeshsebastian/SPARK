import { render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { HandoffQueue, age, defaultApi, type HandoffQueueApi, type HandoffQueueData, type HandoffQueueItem } from './HandoffQueue';

afterEach(() => {
  vi.unstubAllGlobals();
  vi.useRealTimers();
  sessionStorage.clear();
});

const minutesAgo = (m: number) => new Date(Date.now() - m * 60000).toISOString();
const item = (over: Partial<HandoffQueueItem> = {}): HandoffQueueItem => ({
  id: 'h1', reference: 'HO-0112AB', customer: 'Jordan Rivera', reason: 'QUOTE', reasonLabel: 'Custom quote',
  summary: 'Wants a 12-ft entry tree and stair ribbon.', locationName: 'Dallas-Fort Worth', createdUtc: minutesAgo(12), ...over,
});
const data = (items: HandoffQueueItem[] = [item()], over: Partial<HandoffQueueData> = {}): HandoffQueueData => ({
  scope: 'Dallas-Fort Worth', locationScoped: true, items, ...over,
});
const makeApi = (value: HandoffQueueData = data(), result?: unknown): HandoffQueueApi => ({
  list: vi.fn().mockResolvedValue(result ?? { kind: 'ok', value }),
});
const show = (api: HandoffQueueApi) => render(<MemoryRouter><HandoffQueue api={api} /></MemoryRouter>);

describe('HandoffQueue (SCR-045)', () => {
  it('shows the loading state first', () => {
    show({ list: () => new Promise(() => {}) });
    expect(screen.getByText('Loading hand-offs...')).toBeInTheDocument();
  });

  it('AC-085: lists the hand-offs of the staff location with reason, summary and age', async () => {
    show(makeApi(data([item(), item({ id: 'h2', reference: 'HO-0110', customer: 'Lee Park', reasonLabel: 'Unresolved request', summary: 'Asked about a Halloween add-on.', createdUtc: minutesAgo(90) })])));

    expect(await screen.findByRole('heading', { name: 'Assistant hand-offs' })).toBeInTheDocument();
    expect(screen.getByRole('table', { name: 'Queue' })).toBeInTheDocument();
    expect(screen.getByText('HO-0112AB')).toBeInTheDocument();
    expect(screen.getByText('Jordan Rivera')).toBeInTheDocument();
    expect(screen.getByText('Custom quote')).toBeInTheDocument();
    expect(screen.getByText('Wants a 12-ft entry tree and stair ribbon.')).toBeInTheDocument();
    expect(screen.getByText('12 min')).toBeInTheDocument();
    expect(screen.getByText('1 h')).toBeInTheDocument();
    expect(screen.getByText('Dallas-Fort Worth')).toBeInTheDocument();
    expect(screen.getByText('Location-scoped')).toBeInTheDocument();
    expect(screen.getByRole('region', { name: 'Assistant hand-off queue: default state' })).toBeInTheDocument();
  });

  it('does not show the location-scoped tag for central admin', async () => {
    show(makeApi(data([item()], { scope: 'All locations', locationScoped: false })));

    expect(await screen.findByText('All locations')).toBeInTheDocument();
    expect(screen.queryByText('Location-scoped')).not.toBeInTheDocument();
  });

  it('shows the empty state', async () => {
    show(makeApi(data([])));

    expect(await screen.findByText('No hand-offs waiting')).toBeInTheDocument();
    expect(screen.getByText('Customer chats that need a person appear here with a summary.')).toBeInTheDocument();
    expect(screen.getByRole('region', { name: 'Assistant hand-off queue: empty state' })).toBeInTheDocument();
  });

  it('shows forbidden, signed-out and error states', async () => {
    const forbidden = show(makeApi(undefined, { kind: 'forbidden' }));
    expect(await screen.findByText('Not permitted (403)')).toBeInTheDocument();
    forbidden.unmount();

    const signedOut = show(makeApi(undefined, { kind: 'unauthenticated' }));
    expect(await screen.findByRole('link', { name: 'Staff sign-in' })).toBeInTheDocument();
    signedOut.unmount();

    show({ list: vi.fn().mockRejectedValue(new Error('x')) });
    expect(await screen.findByRole('alert')).toHaveTextContent('We could not load this page');
  });

  it('age words minutes, hours and days', () => {
    const now = Date.parse('2026-12-10T12:00:00Z');
    expect(age('2026-12-10T11:59:50Z', now)).toBe('1 min');
    expect(age('2026-12-10T11:48:00Z', now)).toBe('12 min');
    expect(age('2026-12-10T09:00:00Z', now)).toBe('3 h');
    expect(age('2026-12-07T12:00:00Z', now)).toBe('3 d');
    expect(age('2026-12-10T13:00:00Z', now)).toBe('1 min');
  });

  it('defaultApi reads the staff queue with the staff token', async () => {
    sessionStorage.setItem('spark.staff.session', JSON.stringify({ accessToken: 'tok' }));
    const fetchMock = vi.fn().mockResolvedValue({ status: 200, json: async () => data() });
    vi.stubGlobal('fetch', fetchMock);

    const r = await defaultApi.list();

    expect(r.kind).toBe('ok');
    expect(fetchMock.mock.calls[0][0]).toBe('/api/v1/staff/assistant-handoffs');
    expect((fetchMock.mock.calls[0][1] as RequestInit).headers).toMatchObject({ Authorization: 'Bearer tok' });
  });
});
