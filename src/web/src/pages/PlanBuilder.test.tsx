import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { Home } from './Homes';
import type { CatalogEntry } from './Packages';
import { UnauthorizedError } from './Profile';
import { PlanBuilder, currentPlanId, defaultPlanBuilderApi, type PlanBuilderApi, type PlanLineData, type SeasonInfo } from './PlanBuilder';

const maple: Home = {
  id: 'h1', nickname: 'Maple', street: '12 Maple Lane', city: 'Plano', state: 'TX', zip: '75074', country: 'US',
  homeType: 'single-family', sizeSqFt: 2400, notes: null, serviceable: true, locationId: null,
};
const lake: Home = { ...maple, id: 'h2', nickname: null, street: '8 Lakeview Dr', city: 'Frisco' };

const season = (collection: string, year: number, availability: string, opens = '2026-08-01', closes = '2026-11-01'): SeasonInfo => ({
  collection, year, bookingOpens: opens, bookingCloses: closes, availability, selectable: availability === 'open',
});
const SEASONS = [
  season('Fall', 2026, 'open'),
  season('Fall', 2027, 'upcoming', '2027-08-01', '2027-11-01'),
  season('Spring', 2027, 'open', '2026-09-15', '2027-02-01'),
  season('Christmas', 2026, 'upcoming', '2026-11-15', '2026-12-15'),
  season('Summer', 2026, 'closed', '2026-05-01', '2026-09-01'),
];

const pkg = (id: string, name: string, collection: string): CatalogEntry => ({
  id, name, collection, imageUrl: null, altText: null, summary: '', fromPrice: { interior: 39000, exterior: 29000 },
  defaultRooms: 3, tiers: [], roomTypes: [], exteriorAreas: [], interiorItems: [], exteriorItems: [],
});
const PACKAGES: Record<string, CatalogEntry[]> = {
  Fall: [pkg('p-fall', 'Fall Cozy Home', 'Fall'), pkg('p-fall-2', 'Fall Grand', 'Fall'), pkg('p-leak', 'Spring Leak', 'Spring')],
  Spring: [pkg('p-spring', 'Spring Blossom Welcome', 'Spring')],
  Summer: [],
};

const line = (id: string, season: string, year: number, packageId: string, packageName: string, homeId = 'h1'): PlanLineData => ({
  id, homeId, season, year, packageId, packageName,
});

beforeEach(() => {
  sessionStorage.setItem('spark.session', JSON.stringify({ accessToken: 'a', refreshToken: 'r-token' }));
  sessionStorage.setItem('spark.planId', 'plan-1');
});
afterEach(() => {
  vi.unstubAllGlobals();
  sessionStorage.clear();
});

function api(over: Partial<PlanBuilderApi> = {}): PlanBuilderApi {
  return {
    listHomes: () => Promise.resolve([maple, lake]),
    seasons: () => Promise.resolve(SEASONS),
    packages: vi.fn((c: string) => Promise.resolve(PACKAGES[c] ?? [])),
    listLines: () => Promise.resolve([]),
    addLines: vi.fn(() => Promise.resolve({ status: 'ok' as const, lines: [] })),
    removeLine: vi.fn(() => Promise.resolve()),
    ...over,
  };
}

function setup(a: PlanBuilderApi) {
  render(
    <MemoryRouter initialEntries={['/plan-builder']}>
      <Routes>
        <Route path="/plan-builder" element={<PlanBuilder api={a} />} />
        <Route path="/signin" element={<h1>Sign in page</h1>} />
      </Routes>
    </MemoryRouter>,
  );
  return userEvent.setup();
}

describe('PlanBuilder (SCR-012)', () => {
  it('shows a loading state first', () => {
    setup(api({ listHomes: () => new Promise(() => {}) }));
    expect(screen.getByRole('status')).toHaveTextContent('Loading your plan...');
  });

  it('AC-032: shows the four collections, only open seasons are selectable and closed ones show their opening date', async () => {
    setup(api());
    await screen.findByRole('heading', { name: 'Seasonal plan builder' });
    for (const c of ['Fall', 'Spring', 'Christmas', 'Summer']) expect(screen.getByRole('group', { name: c })).toBeInTheDocument();
    expect(screen.getByRole('checkbox', { name: /Fall 2026/ })).toBeEnabled();
    expect(screen.getByRole('checkbox', { name: /Spring 2027/ })).toBeEnabled();
    const xmas = screen.getByRole('checkbox', { name: /Christmas 2026/ });
    expect(xmas).toBeDisabled();
    expect(xmas.closest('label')).toHaveTextContent('Opens Nov 15, 2026');
    expect(screen.getByRole('checkbox', { name: /Fall 2027/ })).toBeDisabled();
    expect(screen.getByRole('checkbox', { name: /Summer 2026/ }).closest('label')).toHaveTextContent('Closed Sep 1, 2026');
  });

  it('shows a note for a collection without a scheduled window', async () => {
    setup(api({ seasons: () => Promise.resolve([season('Fall', 2026, 'open')]) }));
    await screen.findByRole('heading', { name: 'Seasonal plan builder' });
    expect(within(screen.getByRole('group', { name: 'Summer' })).getByText('No booking window is scheduled yet.')).toBeInTheDocument();
  });

  it('shows the empty state with a way to browse packages', async () => {
    setup(api());
    expect(await screen.findByRole('heading', { name: 'Your plan is empty' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Browse packages' })).toHaveAttribute('href', '/packages');
    expect(screen.getByRole('region', { name: 'Plan builder: empty state' })).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Add plan to cart' })).not.toBeInTheDocument();
  });

  it('AC-034: offers only packages of the season collection and keeps Add disabled until each has a package', async () => {
    const a = api();
    const user = setup(a);
    await user.click(await screen.findByRole('checkbox', { name: /Fall 2026/ }));
    const select = await screen.findByLabelText('Package for Fall 2026');
    expect(a.packages).toHaveBeenCalledWith('Fall');
    expect(within(select).getAllByRole('option').map((o) => o.textContent)).toEqual(['Choose a package', 'Fall Cozy Home', 'Fall Grand']);
    expect(screen.getByRole('button', { name: 'Add to plan' })).toBeDisabled();
    expect(screen.getByText('Choose a package for every selected season.')).toBeInTheDocument();
    await user.selectOptions(select, 'p-fall');
    expect(screen.getByRole('button', { name: 'Add to plan' })).toBeEnabled();
  });

  it('says so when no packages are open for the collection', async () => {
    const user = setup(api({ seasons: () => Promise.resolve([season('Summer', 2026, 'open')]) }));
    await user.click(await screen.findByRole('checkbox', { name: /Summer 2026/ }));
    expect(await screen.findByText('No Summer packages are open for booking right now.')).toBeInTheDocument();
  });

  it('shows an error when packages cannot be loaded', async () => {
    const user = setup(api({ packages: () => Promise.reject(new Error('boom')) }));
    await user.click(await screen.findByRole('checkbox', { name: /Fall 2026/ }));
    expect(await screen.findByText('Packages could not be loaded.')).toBeInTheDocument();
  });

  it('AC-033: adds several seasons across years as separate lines, each with its own package', async () => {
    const added = [line('l1', 'Fall', 2026, 'p-fall', 'Fall Cozy Home'), line('l2', 'Spring', 2027, 'p-spring', 'Spring Blossom Welcome')];
    const addLines = vi.fn(() => Promise.resolve({ status: 'ok' as const, lines: added }));
    const user = setup(api({ addLines }));
    await user.click(await screen.findByRole('checkbox', { name: /Fall 2026/ }));
    await user.click(screen.getByRole('checkbox', { name: /Spring 2027/ }));
    await user.selectOptions(await screen.findByLabelText('Package for Fall 2026'), 'p-fall');
    await user.selectOptions(await screen.findByLabelText('Package for Spring 2027'), 'p-spring');
    await user.click(screen.getByRole('button', { name: 'Add to plan' }));

    expect(addLines).toHaveBeenCalledWith('plan-1', 'h1', [
      { season: 'Fall', year: 2026, packageId: 'p-fall' },
      { season: 'Spring', year: 2027, packageId: 'p-spring' },
    ]);
    const table = await screen.findByRole('region', { name: 'Plan lines' });
    expect(within(table).getByRole('rowheader', { name: 'Fall 2026' })).toBeInTheDocument();
    expect(within(table).getByText('Spring Blossom Welcome')).toBeInTheDocument();
    expect(screen.getByText('2 lines')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Add plan to cart' })).toHaveAttribute('href', '/cart');
    expect(screen.getByRole('checkbox', { name: /Fall 2026/ })).toBeDisabled();
  });

  it('AC-034: shows the rejection reason in the error state when the server rejects a package', async () => {
    const addLines = vi.fn(() => Promise.resolve({ status: 'rejected' as const, message: 'Fall Old can only be booked from 2025-08-01 to 2025-11-01.' }));
    const user = setup(api({ addLines }));
    await user.click(await screen.findByRole('checkbox', { name: /Fall 2026/ }));
    await user.selectOptions(await screen.findByLabelText('Package for Fall 2026'), 'p-fall');
    await user.click(screen.getByRole('button', { name: 'Add to plan' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('Fall Old can only be booked from 2025-08-01 to 2025-11-01.');
    expect(screen.getByRole('link', { name: 'Choose another' })).toHaveAttribute('href', '/packages');
    expect(screen.getByRole('heading', { name: 'Your plan is empty' })).toBeInTheDocument();
  });

  it('shows a generic message when adding fails unexpectedly', async () => {
    const user = setup(api({ addLines: () => Promise.reject(new Error('boom')) }));
    await user.click(await screen.findByRole('checkbox', { name: /Fall 2026/ }));
    await user.selectOptions(await screen.findByLabelText('Package for Fall 2026'), 'p-fall');
    await user.click(screen.getByRole('button', { name: 'Add to plan' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Something went wrong. Please try again.');
  });

  it('unticking a season removes its package choice', async () => {
    const user = setup(api());
    const box = await screen.findByRole('checkbox', { name: /Fall 2026/ });
    await user.click(box);
    expect(await screen.findByLabelText('Package for Fall 2026')).toBeInTheDocument();
    await user.click(box);
    expect(screen.queryByLabelText('Package for Fall 2026')).not.toBeInTheDocument();
  });

  it('lists lines per home and switches homes', async () => {
    const lines = [line('l1', 'Fall', 2026, 'p-fall', 'Fall Cozy Home'), line('l2', 'Spring', 2027, 'p-spring', 'Spring Blossom', 'h2')];
    const user = setup(api({ listLines: () => Promise.resolve(lines) }));
    expect(await screen.findByText('Fall Cozy Home')).toBeInTheDocument();
    expect(screen.queryByText('Spring Blossom')).not.toBeInTheDocument();
    await user.selectOptions(screen.getByLabelText('Home'), 'h2');
    expect(screen.getByText('Spring Blossom')).toBeInTheDocument();
    expect(sessionStorage.getItem('spark.selectedHome')).toBe('h2');
    expect(screen.getByRole('checkbox', { name: /Fall 2026/ })).toBeEnabled();
  });

  it('uses the selected home from the session', async () => {
    sessionStorage.setItem('spark.selectedHome', 'h2');
    setup(api());
    expect(await screen.findByLabelText('Home')).toHaveValue('h2');
  });

  it('removes a line', async () => {
    const removeLine = vi.fn(() => Promise.resolve());
    const user = setup(api({ listLines: () => Promise.resolve([line('l1', 'Fall', 2026, 'p-fall', 'Fall Cozy Home')]), removeLine }));
    await user.click(await screen.findByRole('button', { name: 'Remove Fall 2026' }));
    expect(removeLine).toHaveBeenCalledWith('plan-1', 'l1');
    expect(await screen.findByRole('heading', { name: 'Your plan is empty' })).toBeInTheDocument();
  });

  it('shows a message when a line cannot be removed', async () => {
    const user = setup(api({ listLines: () => Promise.resolve([line('l1', 'Fall', 2026, 'p-fall', 'Fall Cozy Home')]), removeLine: () => Promise.reject(new Error('x')) }));
    await user.click(await screen.findByRole('button', { name: 'Remove Fall 2026' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('The line was not removed.');
    expect(screen.getByText('Fall Cozy Home')).toBeInTheDocument();
  });

  it('offers to add a home when there are none', async () => {
    setup(api({ listHomes: () => Promise.resolve([]) }));
    expect(await screen.findByRole('link', { name: 'Add a home' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Add to plan' })).not.toBeInTheDocument();
  });

  it('shows the error state when loading fails and retries', async () => {
    const listHomes = vi.fn().mockRejectedValueOnce(new Error('boom')).mockResolvedValueOnce([maple]);
    const user = setup(api({ listHomes }));
    expect(await screen.findByRole('alert')).toHaveTextContent('We could not load the plan builder.');
    await user.click(screen.getByRole('button', { name: 'Try again' }));
    expect(await screen.findByRole('heading', { name: 'Seasonal plan builder' })).toBeInTheDocument();
  });

  it('redirects to sign in without a session, on 401 while loading and on 401 while adding', async () => {
    sessionStorage.removeItem('spark.session');
    setup(api());
    expect(await screen.findByRole('heading', { name: 'Sign in page' })).toBeInTheDocument();
  });

  it('redirects to sign in when the API answers 401', async () => {
    setup(api({ listLines: () => Promise.reject(new UnauthorizedError()) }));
    expect(await screen.findByRole('heading', { name: 'Sign in page' })).toBeInTheDocument();
  });

  it('redirects to sign in when adding is unauthorized', async () => {
    const user = setup(api({ addLines: () => Promise.reject(new UnauthorizedError()) }));
    await user.click(await screen.findByRole('checkbox', { name: /Fall 2026/ }));
    await user.selectOptions(await screen.findByLabelText('Package for Fall 2026'), 'p-fall');
    await user.click(screen.getByRole('button', { name: 'Add to plan' }));
    expect(await screen.findByRole('heading', { name: 'Sign in page' })).toBeInTheDocument();
  });
});

describe('currentPlanId', () => {
  it('creates a plan id once and reuses it', () => {
    sessionStorage.removeItem('spark.planId');
    const id = currentPlanId();
    expect(id).toMatch(/^[0-9a-f-]{36}$/);
    expect(currentPlanId()).toBe(id);
  });
});

describe('defaultPlanBuilderApi', () => {
  const ok = (body: unknown, status = 200) => vi.fn().mockResolvedValue({ ok: status < 400, status, json: () => Promise.resolve(body) });

  it('loads seasons anonymously and lists lines with the session credential', async () => {
    const fetchMock = ok({ seasons: SEASONS, lines: [] });
    vi.stubGlobal('fetch', fetchMock);
    expect(await defaultPlanBuilderApi.seasons()).toEqual(SEASONS);
    expect(fetchMock).toHaveBeenCalledWith('/api/v1/seasons');
    await defaultPlanBuilderApi.listLines('p 1');
    expect(fetchMock).toHaveBeenLastCalledWith('/api/v1/me/plans/p%201/lines', { headers: expect.objectContaining({ Authorization: 'Bearer r-token' }) });
  });

  it('loads packages of the collection through the public catalog', async () => {
    const fetchMock = ok({ count: 1, packages: [PACKAGES.Fall[0]] });
    vi.stubGlobal('fetch', fetchMock);
    expect(await defaultPlanBuilderApi.packages('Fall')).toHaveLength(1);
    expect(fetchMock).toHaveBeenCalledWith('/api/v1/catalog/packages?season=Fall');
  });

  it('posts selections and maps 201 to ok and rule failures to a message', async () => {
    const sels = [{ season: 'Fall', year: 2026, packageId: 'p-fall' }];
    vi.stubGlobal('fetch', ok({ lines: [line('l1', 'Fall', 2026, 'p-fall', 'x')] }, 201));
    expect(await defaultPlanBuilderApi.addLines('p1', 'h1', sels)).toMatchObject({ status: 'ok' });
    const fetchMock = ok({ message: 'Fall 2027 opens for booking on 2027-08-01.' }, 422);
    vi.stubGlobal('fetch', fetchMock);
    expect(await defaultPlanBuilderApi.addLines('p1', 'h1', sels)).toEqual({ status: 'rejected', message: 'Fall 2027 opens for booking on 2027-08-01.' });
    expect(JSON.parse((fetchMock.mock.calls[0][1] as { body: string }).body)).toEqual({ homeId: 'h1', selections: sels });
  });

  it('throws on 401 and unexpected failures', async () => {
    vi.stubGlobal('fetch', ok({}, 401));
    await expect(defaultPlanBuilderApi.listLines('p1')).rejects.toBeInstanceOf(UnauthorizedError);
    await expect(defaultPlanBuilderApi.addLines('p1', 'h1', [])).rejects.toBeInstanceOf(UnauthorizedError);
    await expect(defaultPlanBuilderApi.removeLine('p1', 'l1')).rejects.toBeInstanceOf(UnauthorizedError);
    vi.stubGlobal('fetch', ok({}, 500));
    await expect(defaultPlanBuilderApi.listLines('p1')).rejects.toThrow();
    await expect(defaultPlanBuilderApi.seasons()).rejects.toThrow();
    await expect(defaultPlanBuilderApi.addLines('p1', 'h1', [])).rejects.toThrow();
    await expect(defaultPlanBuilderApi.removeLine('p1', 'l1')).rejects.toThrow();
  });

  it('removes a line and tolerates 404', async () => {
    const fetchMock = ok({}, 404);
    vi.stubGlobal('fetch', fetchMock);
    await expect(defaultPlanBuilderApi.removeLine('p1', 'l1')).resolves.toBeUndefined();
    expect(fetchMock).toHaveBeenCalledWith('/api/v1/me/plans/p1/lines/l1', expect.objectContaining({ method: 'DELETE' }));
  });
});
