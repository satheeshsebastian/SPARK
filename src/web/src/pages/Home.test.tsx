import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { Home, defaultHomeApi, interestLabel, type HomeApi, type HomeFeedData } from './Home';
import type { CatalogEntry } from './Packages';
import { UnauthorizedError } from './Profile';

const pkg = (over: Partial<CatalogEntry> = {}): CatalogEntry => ({
  id: 'p1', name: 'Spring Cottage Blossom', collection: 'Spring', imageUrl: null, altText: null, summary: 'Fresh florals',
  fromPrice: { interior: 36000, exterior: 27000 }, defaultRooms: 3, tiers: ['Essential', 'Signature', 'Premium'],
  roomTypes: ['Living room'], exteriorAreas: ['Porch'], interiorItems: [], exteriorItems: [], ...over,
});

const feed = (over: Partial<HomeFeedData> = {}): HomeFeedData => ({
  firstName: 'Jordan', newUser: false, scope: 'MATCHED',
  interests: { roomTypes: [], styles: ['Classic', 'Cottage'], colors: [] },
  points: { balance: 1240 },
  offers: [{ id: 'R25', name: '$25 off your next order', points: 500, value: { minor: 2500 } }],
  count: 1, packages: [pkg()], ...over,
});

function setup(api: HomeApi) {
  render(
    <MemoryRouter initialEntries={['/home']}>
      <Routes>
        <Route path="/home" element={<Home api={api} />} />
        <Route path="/signin" element={<h1>Sign in page</h1>} />
        <Route path="/packages" element={<h1>Packages page</h1>} />
      </Routes>
    </MemoryRouter>,
  );
  return userEvent.setup();
}

afterEach(() => {
  vi.unstubAllGlobals();
  sessionStorage.clear();
});

describe('Home (SCR-004)', () => {
  it('shows a loading state first', () => {
    setup({ load: () => new Promise(() => {}) });
    expect(screen.getByRole('status')).toHaveAttribute('aria-busy', 'true');
    expect(screen.getByText('Loading your home...')).toBeInTheDocument();
  });

  it('shows matching packages, eligible offers and the points balance (AC-104)', async () => {
    setup({ load: () => Promise.resolve(feed()) });

    expect(await screen.findByRole('heading', { name: 'Hello, Jordan', level: 1 })).toBeInTheDocument();
    expect(screen.getByText('1,240')).toBeInTheDocument();
    expect(screen.getByText(/\$25 off your next order \(500 pts, worth \$25\.00\)/)).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Picked for your style: Classic, Cottage' })).toBeInTheDocument();
    const card = screen.getByRole('article');
    expect(within(card).getByRole('heading', { name: 'Spring Cottage Blossom' })).toBeInTheDocument();
    expect(within(card).getByText('$360.00')).toBeInTheDocument();
    expect(within(card).getByRole('link', { name: 'View contents of Spring Cottage Blossom' })).toHaveAttribute('href', '/packages/p1');
    expect(screen.getByRole('link', { name: 'View activity' })).toHaveAttribute('href', '/loyalty');
  });

  it('explains when no rewards are ready and when no package matches', async () => {
    setup({ load: () => Promise.resolve(feed({ offers: [], packages: [], count: 0 })) });

    expect(await screen.findByText(/No rewards are ready to redeem yet/)).toBeInTheDocument();
    expect(screen.getByText(/No packages match your stated interests/)).toBeInTheDocument();
  });

  it('offers browsing the full catalog regardless of preferences (AC-105)', async () => {
    const user = setup({ load: () => Promise.resolve(feed()) });

    const link = await screen.findByRole('link', { name: 'Browse all packages' });
    expect(link).toHaveAttribute('href', '/packages');
    await user.click(link);
    expect(await screen.findByRole('heading', { name: 'Packages page' })).toBeInTheDocument();
  });

  it('shows the new-user state with browse and add-home actions', async () => {
    setup({ load: () => Promise.resolve(feed({ newUser: true, packages: [], count: 0, interests: { roomTypes: [], styles: [], colors: [] } })) });

    expect(await screen.findByRole('heading', { name: 'Welcome to SPARK' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Let us find your first package' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Browse packages' })).toHaveAttribute('href', '/packages');
    expect(screen.getByRole('link', { name: 'Add my home' })).toHaveAttribute('href', '/account/homes');
  });

  it('shows the error state with browse and retry, and recovers on retry', async () => {
    const load = vi.fn<HomeApi['load']>().mockRejectedValueOnce(new Error('boom')).mockResolvedValueOnce(feed());
    const user = setup({ load });

    expect(await screen.findByRole('alert')).toHaveTextContent('We could not load your recommendations. Packages are still available.');
    expect(screen.getByRole('link', { name: 'Browse packages' })).toHaveAttribute('href', '/packages');
    await user.click(screen.getByRole('button', { name: 'Try again' }));
    expect(await screen.findByRole('heading', { name: 'Hello, Jordan' })).toBeInTheDocument();
    expect(load).toHaveBeenCalledTimes(2);
  });

  it('sends a signed-out customer to sign in', async () => {
    setup({ load: () => Promise.reject(new UnauthorizedError()) });
    expect(await screen.findByRole('heading', { name: 'Sign in page' })).toBeInTheDocument();
  });

  it('greets without a name when none is known', async () => {
    setup({ load: () => Promise.resolve(feed({ firstName: null, interests: { roomTypes: [], styles: [], colors: [] } })) });
    expect(await screen.findByRole('heading', { name: 'Hello', level: 1 })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Picked for you' })).toBeInTheDocument();
  });

  it('lists styles, rooms and colors in the interest label', () => {
    expect(interestLabel({ styles: ['Cottage'], roomTypes: ['Porch'], colors: ['Teal'] })).toBe('Cottage, Porch, Teal');
  });

  it('loads the feed with the session credential and maps 401 and failures', async () => {
    sessionStorage.setItem('spark.session', JSON.stringify({ refreshToken: 'tok' }));
    const fetchMock = vi.fn().mockResolvedValue(new Response(JSON.stringify(feed()), { status: 200 }));
    vi.stubGlobal('fetch', fetchMock);

    await expect(defaultHomeApi.load()).resolves.toMatchObject({ firstName: 'Jordan' });
    expect(fetchMock.mock.calls[0][0]).toBe('/api/v1/me/home-feed');
    expect((fetchMock.mock.calls[0][1] as { headers: Record<string, string> }).headers.Authorization).toBe('Bearer tok');

    fetchMock.mockResolvedValueOnce(new Response('{}', { status: 401 }));
    await expect(defaultHomeApi.load()).rejects.toBeInstanceOf(UnauthorizedError);
    fetchMock.mockResolvedValueOnce(new Response('{}', { status: 500 }));
    await expect(defaultHomeApi.load()).rejects.toThrow('Could not load the home feed');
  });
});
