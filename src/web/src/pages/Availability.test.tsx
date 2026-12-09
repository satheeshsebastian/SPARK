import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { UnauthorizedError } from './Profile';
import type { Home } from './Homes';
import { Availability, defaultAvailabilityApi, formatBookableDate, type AvailabilityApi, type HomeAvailability } from './Availability';

const maple: Home = {
  id: 'h1', nickname: 'Maple Street house', street: '412 Maple St', city: 'Plano', state: 'TX', zip: '75074', country: 'US',
  homeType: 'single-family', sizeSqFt: 2400, notes: null, serviceable: false, locationId: null,
};
const elm: Home = { ...maple, id: 'h2', nickname: null, street: 'Elm Street', city: 'Anchorage', state: 'AK', zip: '99501' };

const served: HomeAvailability = {
  serviceable: true, locationId: 'l1', locationName: 'Dallas-Fort Worth', timeZone: 'America/Chicago', nextBookableDate: '2026-12-11', canCheckout: true,
};
const notServed: HomeAvailability = { serviceable: false, locationId: null, locationName: null, timeZone: null, nextBookableDate: null, canCheckout: false };

beforeEach(() => sessionStorage.setItem('spark.session', JSON.stringify({ accessToken: 'a', refreshToken: 'r-token' })));
afterEach(() => {
  vi.unstubAllGlobals();
  sessionStorage.clear();
});

function api(homes: Home[], byHome: Record<string, HomeAvailability | null>, over: Partial<AvailabilityApi> = {}): AvailabilityApi {
  return {
    listHomes: () => Promise.resolve(homes),
    check: vi.fn((id: string) => Promise.resolve(byHome[id] ?? null)),
    ...over,
  };
}

function setup(a: AvailabilityApi, url = '/availability') {
  render(
    <MemoryRouter initialEntries={[url]}>
      <Routes>
        <Route path="/availability" element={<Availability api={a} />} />
        <Route path="/signin" element={<h1>Sign in page</h1>} />
        <Route path="/account/homes" element={<h1>Homes page</h1>} />
      </Routes>
    </MemoryRouter>,
  );
  return userEvent.setup();
}

describe('Availability (SCR-008)', () => {
  it('shows a loading state first', () => {
    setup(api([maple], {}, { listHomes: () => new Promise(() => {}) }));
    expect(screen.getByRole('status')).toHaveTextContent('Loading availability...');
  });

  it('AC-055: shows serviceable, serving location and next bookable date for the home', async () => {
    setup(api([maple], { h1: served }));
    expect(await screen.findByText('Serviceable')).toBeInTheDocument();
    expect(screen.getByText('Dallas-Fort Worth')).toBeInTheDocument();
    expect(screen.getByText(/time zone: Central/)).toBeInTheDocument();
    expect(screen.getByText('Fri, Dec 11, 2026')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Start a plan for this home' })).toBeInTheDocument();
  });

  it('AC-055: says so when the location has no open dates', async () => {
    setup(api([maple], { h1: { ...served, nextBookableDate: null } }));
    expect(await screen.findByText('No dates are open right now')).toBeInTheDocument();
  });

  it('AC-056: shows the not-serviceable message with no checkout path and lets the customer pick another home', async () => {
    const user = setup(api([maple, elm], { h1: served, h2: notServed }), '/availability?homeId=h2');
    expect(await screen.findByText(/We do not serve this address yet/)).toBeInTheDocument();
    expect(screen.getByText('Elm Street, Anchorage, AK 99501')).toBeInTheDocument();
    expect(screen.getByText(/cannot check out items for this home/)).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: /Start a plan/ })).not.toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Browse packages' })).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Choose a different home' }));
    expect(screen.getByLabelText('Home')).toBeInTheDocument();
    expect(screen.queryByText(/We do not serve/)).not.toBeInTheDocument();
  });

  it('checks the home picked in the selector when the button is pressed', async () => {
    const a = api([maple, elm], { h1: served, h2: notServed });
    const user = setup(a);
    await screen.findByText('Serviceable');
    await user.selectOptions(screen.getByLabelText('Home'), 'h2');
    await user.click(screen.getByRole('button', { name: 'Check availability' }));
    expect(await screen.findByText(/We do not serve this address yet/)).toBeInTheDocument();
    expect(a.check).toHaveBeenLastCalledWith('h2');
    expect(sessionStorage.getItem('spark.selectedHome')).toBe('h2');
  });

  it('uses the selected home from the session when no homeId is in the URL', async () => {
    sessionStorage.setItem('spark.selectedHome', 'h2');
    const a = api([maple, elm], { h1: served, h2: notServed });
    setup(a);
    await screen.findByText(/We do not serve this address yet/);
    expect(a.check).toHaveBeenCalledWith('h2');
  });

  it('offers to add a home when there are none', async () => {
    setup(api([], {}));
    expect(await screen.findByRole('link', { name: 'Add a home' })).toBeInTheDocument();
  });

  it('shows the error state and retries the failed check', async () => {
    const check = vi.fn().mockRejectedValueOnce(new Error('boom')).mockResolvedValueOnce(served);
    const user = setup(api([maple], {}, { check }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Availability could not be checked right now.');
    await user.click(screen.getByRole('button', { name: 'Try again' }));
    expect(await screen.findByText('Serviceable')).toBeInTheDocument();
  });

  it('shows the error state when homes cannot be loaded and retries', async () => {
    const listHomes = vi.fn().mockRejectedValueOnce(new Error('boom')).mockResolvedValueOnce([maple]);
    const user = setup(api([], { h1: served }, { listHomes }));
    await user.click(await screen.findByRole('button', { name: 'Try again' }));
    expect(await screen.findByText('Serviceable')).toBeInTheDocument();
  });

  it('shows the error state when the home no longer exists', async () => {
    setup(api([maple], { h1: null }));
    expect(await screen.findByRole('alert')).toBeInTheDocument();
  });

  it('redirects to sign in without a session or on 401', async () => {
    sessionStorage.clear();
    setup(api([maple], {}));
    expect(await screen.findByRole('heading', { name: 'Sign in page' })).toBeInTheDocument();
  });

  it('redirects to sign in when the API answers 401', async () => {
    setup(api([maple], {}, { listHomes: () => Promise.reject(new UnauthorizedError()) }));
    expect(await screen.findByRole('heading', { name: 'Sign in page' })).toBeInTheDocument();
  });
});

describe('defaultAvailabilityApi', () => {
  it('requests the home availability with the session credential', async () => {
    const fetchMock = vi.fn().mockResolvedValue({ ok: true, status: 200, json: () => Promise.resolve({ availability: served }) });
    vi.stubGlobal('fetch', fetchMock);
    expect(await defaultAvailabilityApi.check('h 1')).toEqual(served);
    const [url, init] = fetchMock.mock.calls[0] as [string, { headers: Record<string, string> }];
    expect(url).toBe('/api/v1/me/homes/h%201/availability');
    expect(init.headers.Authorization).toBe('Bearer r-token');
  });

  it('maps 404 to null, 401 to UnauthorizedError and other failures to errors', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ ok: false, status: 404 }));
    expect(await defaultAvailabilityApi.check('x')).toBeNull();
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ ok: false, status: 401 }));
    await expect(defaultAvailabilityApi.check('x')).rejects.toBeInstanceOf(UnauthorizedError);
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ ok: false, status: 500 }));
    await expect(defaultAvailabilityApi.check('x')).rejects.toThrow();
  });
});

describe('formatBookableDate', () => {
  it('formats an ISO date the way the prototype shows it', () => {
    expect(formatBookableDate('2026-12-11')).toBe('Fri, Dec 11, 2026');
  });
});
