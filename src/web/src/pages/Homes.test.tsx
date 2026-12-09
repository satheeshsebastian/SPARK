import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { UnauthorizedError } from './Profile';
import { Homes, SELECTED_HOME_KEY, defaultApi, getSelectedHomeId, type Home, type HomeInput, type HomesApi } from './Homes';

const maple: Home = {
  id: 'h1', nickname: 'Maple Street house', street: '412 Maple St', city: 'Plano', state: 'TX', zip: '75074', country: 'US',
  homeType: 'single-family', sizeSqFt: 2400, notes: null, serviceable: true, locationId: null,
};
const lake: Home = { ...maple, id: 'h2', nickname: 'Lake cottage', street: '88 Lakeshore Dr', city: 'Marietta', state: 'GA', zip: '30060', homeType: 'townhome', sizeSqFt: 1600, serviceable: false };

beforeEach(() => sessionStorage.setItem('spark.session', JSON.stringify({ accessToken: 'a', refreshToken: 'r-token' })));
afterEach(() => {
  vi.unstubAllGlobals();
  sessionStorage.clear();
});

function fakeApi(initial: Home[], overrides: Partial<HomesApi> = {}): HomesApi & { store: Home[] } {
  const store = [...initial];
  return {
    store,
    list: () => Promise.resolve([...store]),
    create: (h: HomeInput) => {
      store.push({ ...maple, id: `n${store.length}`, nickname: h.nickname || null, street: h.street, city: h.city, state: h.state, zip: h.zip, sizeSqFt: h.sizeSqFt ?? 0 });
      return Promise.resolve({ status: 'ok' as const, home: store[store.length - 1] });
    },
    update: (id: string, h: HomeInput) => {
      const i = store.findIndex((x) => x.id === id);
      store[i] = { ...store[i], street: h.street, city: h.city, zip: h.zip, state: h.state };
      return Promise.resolve({ status: 'ok' as const, home: store[i] });
    },
    remove: (id: string) => { store.splice(store.findIndex((x) => x.id === id), 1); return Promise.resolve(); },
    ...overrides,
  };
}

function setup(api: HomesApi) {
  render(
    <MemoryRouter initialEntries={['/account/homes']}>
      <Routes>
        <Route path="/account/homes" element={<Homes api={api} />} />
        <Route path="/availability" element={<h1>Availability page</h1>} />
        <Route path="/signin" element={<h1>Sign in page</h1>} />
      </Routes>
    </MemoryRouter>,
  );
  return userEvent.setup();
}

async function fillHome(user: ReturnType<typeof userEvent.setup>, o: { street?: string; city?: string; zip?: string; size?: string } = {}) {
  await user.type(screen.getByLabelText(/^Street address/), o.street ?? '1 Test Ln');
  await user.type(screen.getByLabelText(/^City/), o.city ?? 'Plano');
  await user.type(screen.getByLabelText(/^ZIP code/), o.zip ?? '75074');
  await user.type(screen.getByLabelText(/^Size/), o.size ?? '1800');
}

describe('Homes (SCR-006)', () => {
  it('shows loading then the list of homes with details (default state)', async () => {
    let resolve: (h: Home[]) => void = () => {};
    setup(fakeApi([], { list: () => new Promise((r) => { resolve = r; }) }));
    expect(screen.getByText('Loading your homes...')).toBeInTheDocument();
    resolve([maple, lake]);
    expect(await screen.findByRole('heading', { name: 'Maple Street house' })).toBeInTheDocument();
    expect(screen.getByText(/412 Maple St, Plano, TX 75074/)).toBeInTheDocument();
    expect(screen.getByText(/Single-family, 2,400 sq ft/)).toBeInTheDocument();
    expect(screen.getAllByText('Serviceable')).toHaveLength(1);
    expect(screen.getByRole('link', { name: 'Contact' })).toHaveAttribute('href', '/account/profile');
  });

  it('shows the empty state with the add form when there are no homes', async () => {
    setup(fakeApi([]));
    expect(await screen.findByRole('heading', { name: 'No homes yet' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Add a home' })).toBeInTheDocument();
  });

  it('shows the error state when loading fails and retries', async () => {
    let calls = 0;
    const user = setup(fakeApi([maple], { list: () => (++calls === 1 ? Promise.reject(new Error('x')) : Promise.resolve([maple])) }));
    expect(await screen.findByRole('alert')).toHaveTextContent('We could not load your homes.');
    await user.click(screen.getByRole('button', { name: 'Try again' }));
    expect(await screen.findByRole('heading', { name: 'Maple Street house' })).toBeInTheDocument();
  });

  it('adds a home and lists it (AC-008)', async () => {
    const api = fakeApi([maple]);
    const user = setup(api);
    await user.click(await screen.findByRole('button', { name: 'Add a home' }));
    await fillHome(user, { street: '9 New Rd' });
    await user.click(screen.getByRole('button', { name: 'Save home' }));

    expect(await screen.findByText('Home saved. We will check service availability next.')).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: '9 New Rd' })).toBeInTheDocument();
  });

  it('sends the US country and chosen type/size to the API', async () => {
    const create = vi.fn(() => Promise.resolve({ status: 'ok' as const, home: maple }));
    const user = setup(fakeApi([], { create }));
    await screen.findByRole('heading', { name: 'No homes yet' });
    await fillHome(user);
    await user.selectOptions(screen.getByLabelText('Home type'), 'condo');
    await user.selectOptions(screen.getByLabelText('State'), 'GA');
    await user.click(screen.getByRole('button', { name: 'Save home' }));
    expect(create).toHaveBeenCalledWith({ nickname: '', street: '1 Test Ln', city: 'Plano', state: 'GA', zip: '75074', country: 'US', homeType: 'condo', sizeSqFt: 1800 });
  });

  it('shows a field error for a rejected non-US ZIP and keeps the form', async () => {
    const user = setup(fakeApi([], { create: () => Promise.resolve({ status: 'invalid', fields: { zip: 'Enter a US ZIP code. SPARK serves US homes only.' } }) }));
    await screen.findByRole('heading', { name: 'No homes yet' });
    await fillHome(user, { zip: 'M5V 2T6' });
    await user.click(screen.getByRole('button', { name: 'Save home' }));

    expect(await screen.findByText('Please fix the field below.')).toBeInTheDocument();
    expect(screen.getByLabelText(/^ZIP code/)).toHaveAttribute('aria-invalid', 'true');
    expect(screen.getByText('Enter a US ZIP code. SPARK serves US homes only.')).toBeInTheDocument();
    expect(screen.getByLabelText(/^ZIP code/)).toHaveValue('M5V 2T6');
  });

  it('pluralises the summary for several field errors', async () => {
    const user = setup(fakeApi([], { create: () => Promise.resolve({ status: 'invalid', fields: { zip: 'a', city: 'b' } }) }));
    await screen.findByRole('heading', { name: 'No homes yet' });
    await user.click(screen.getByRole('button', { name: 'Save home' }));
    expect(await screen.findByText('Please fix the fields below.')).toBeInTheDocument();
  });

  it('edits an existing home', async () => {
    const api = fakeApi([maple, lake]);
    const user = setup(api);
    await user.click(await screen.findByRole('button', { name: 'Edit Lake cottage' }));
    expect(screen.getByRole('heading', { name: 'Edit home' })).toBeInTheDocument();
    expect(screen.getByLabelText(/^Street address/)).toHaveValue('88 Lakeshore Dr');
    const street = screen.getByLabelText(/^Street address/);
    await user.clear(street);
    await user.type(street, '90 Lakeshore Dr');
    await user.click(screen.getByRole('button', { name: 'Save home' }));

    expect(await screen.findByText(/90 Lakeshore Dr, Marietta/)).toBeInTheDocument();
    expect(api.store.find((h) => h.id === 'h2')?.street).toBe('90 Lakeshore Dr');
  });

  it('removes a home', async () => {
    const user = setup(fakeApi([maple, lake]));
    await user.click(await screen.findByRole('button', { name: 'Remove Maple Street house' }));
    expect(await screen.findByText('Home removed.')).toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'Maple Street house' })).not.toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Lake cottage' })).toBeInTheDocument();
  });

  it('shows an alert when saving or removing fails', async () => {
    const user = setup(fakeApi([maple], { remove: () => Promise.reject(new Error('x')), create: () => Promise.reject(new Error('y')) }));
    await user.click(await screen.findByRole('button', { name: 'Remove Maple Street house' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('We could not remove that home.');
    await user.click(screen.getByRole('button', { name: 'Add a home' }));
    await fillHome(user);
    await user.click(screen.getByRole('button', { name: 'Save home' }));
    expect(await screen.findByText('We could not save your home. Please try again.')).toBeInTheDocument();
  });

  it('selecting a home stores only that home for the flow (AC-009)', async () => {
    const user = setup(fakeApi([maple, lake]));
    const card = (await screen.findByRole('heading', { name: 'Lake cottage' })).closest('article')!;
    await user.click(within(card).getByRole('link', { name: /Check availability/ }));

    expect(getSelectedHomeId()).toBe('h2');
    expect(await screen.findByRole('heading', { name: 'Availability page' })).toBeInTheDocument();
  });

  it('clears the selection when the selected home is removed and marks the selected home', async () => {
    sessionStorage.setItem(SELECTED_HOME_KEY, 'h1');
    const user = setup(fakeApi([maple, lake]));
    const card = (await screen.findByRole('heading', { name: 'Maple Street house' })).closest('article')!;
    expect(within(card).getByText('Selected')).toBeInTheDocument();
    await user.click(within(card).getByRole('button', { name: /Remove/ }));
    await screen.findByText('Home removed.');
    expect(getSelectedHomeId()).toBeNull();
  });

  it('cancel closes the edit form', async () => {
    const user = setup(fakeApi([maple]));
    await user.click(await screen.findByRole('button', { name: 'Edit Maple Street house' }));
    await user.click(screen.getByRole('button', { name: 'Cancel' }));
    expect(screen.queryByRole('heading', { name: 'Edit home' })).not.toBeInTheDocument();
  });

  it('redirects to sign-in without a session or on 401', async () => {
    sessionStorage.clear();
    setup(fakeApi([]));
    expect(await screen.findByRole('heading', { name: 'Sign in page' })).toBeInTheDocument();
  });

  it('redirects to sign-in when the API answers 401', async () => {
    setup(fakeApi([], { list: () => Promise.reject(new UnauthorizedError()) }));
    expect(await screen.findByRole('heading', { name: 'Sign in page' })).toBeInTheDocument();
  });
});

describe('homes API client', () => {
  const json = (body: unknown, status = 200) => vi.fn(() => Promise.resolve(new Response(JSON.stringify(body), { status })));

  it('lists with the session credential', async () => {
    const f = json({ homes: [maple] });
    vi.stubGlobal('fetch', f);
    expect(await defaultApi.list()).toEqual([maple]);
    expect(f).toHaveBeenCalledWith('/api/v1/me/homes', { headers: expect.objectContaining({ Authorization: 'Bearer r-token' }) });
  });

  it('create/update return ok, 422 field errors, and throw otherwise', async () => {
    const input: HomeInput = { nickname: '', street: 's', city: 'c', state: 'TX', zip: '75074', country: 'US', homeType: 'condo', sizeSqFt: 900 };
    vi.stubGlobal('fetch', json(maple, 201));
    expect(await defaultApi.create(input)).toEqual({ status: 'ok', home: maple });
    vi.stubGlobal('fetch', json({ fields: { zip: 'bad' } }, 422));
    expect(await defaultApi.update('h1', input)).toEqual({ status: 'invalid', fields: { zip: 'bad' } });
    vi.stubGlobal('fetch', json({}, 401));
    await expect(defaultApi.create(input)).rejects.toBeInstanceOf(UnauthorizedError);
    vi.stubGlobal('fetch', json({}, 500));
    await expect(defaultApi.create(input)).rejects.toThrow('Could not save home');
  });

  it('list and remove map statuses', async () => {
    vi.stubGlobal('fetch', json({}, 401));
    await expect(defaultApi.list()).rejects.toBeInstanceOf(UnauthorizedError);
    vi.stubGlobal('fetch', json({}, 500));
    await expect(defaultApi.list()).rejects.toThrow('Could not load homes');
    vi.stubGlobal('fetch', vi.fn(() => Promise.resolve(new Response(null, { status: 204 }))));
    await expect(defaultApi.remove('h1')).resolves.toBeUndefined();
    vi.stubGlobal('fetch', json({}, 404));
    await expect(defaultApi.remove('h1')).resolves.toBeUndefined();
    vi.stubGlobal('fetch', json({}, 401));
    await expect(defaultApi.remove('h1')).rejects.toBeInstanceOf(UnauthorizedError);
    vi.stubGlobal('fetch', json({}, 500));
    await expect(defaultApi.remove('h1')).rejects.toThrow('Could not remove home');
  });
});
