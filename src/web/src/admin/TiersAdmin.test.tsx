import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { routes } from '../routes/registry';
import { STAFF_SESSION_KEY } from './StaffSignIn';
import { TiersAdmin, defaultApi, type LoadResult, type TiersApi } from './TiersAdmin';

afterEach(() => {
  vi.unstubAllGlobals();
  sessionStorage.clear();
});

const data = {
  kind: 'ok' as const,
  tiers: [
    { id: 't1', code: 'ESSENTIAL', name: 'Essential', description: 'core items', qualityRules: null, version: 1 },
    { id: 't2', code: 'SIGNATURE', name: 'Signature', description: null, qualityRules: 'Upgraded', version: 1 },
    { id: 't3', code: 'PREMIUM', name: 'Premium', description: 'full styling', qualityRules: null, version: 1 },
  ],
  roomTypes: [{ id: 'r1', name: 'Living room', active: true, version: 1 }, { id: 'r2', name: 'Den', active: false, version: 2 }],
  exteriorAreas: [{ id: 'e1', name: 'Porch', active: true, version: 1 }],
};

const makeApi = (over: Partial<TiersApi> = {}): TiersApi => ({
  load: vi.fn().mockResolvedValue(data as LoadResult),
  updateTier: vi.fn().mockImplementation((id, input) => Promise.resolve({ kind: 'ok', value: { ...data.tiers.find((t) => t.id === id)!, ...input, version: 2 } })),
  createArea: vi.fn().mockResolvedValue({ kind: 'ok', value: { id: 'n1', name: 'Bedroom', active: true, version: 1 } }),
  updateArea: vi.fn().mockImplementation((_k, id, input) => Promise.resolve({ kind: 'ok', value: { id, name: input.name, active: input.active, version: 3 } })),
  ...over,
});

const show = (api: TiersApi) => render(<MemoryRouter><TiersAdmin api={api} /></MemoryRouter>);

describe('TiersAdmin (SCR-055)', () => {
  it('shows loading first', () => {
    show(makeApi({ load: () => new Promise(() => {}) }));
    expect(screen.getByRole('status')).toHaveAttribute('aria-busy', 'true');
  });

  it('shows the default state with tiers, room types and exterior areas', async () => {
    show(makeApi());
    expect(await screen.findByRole('heading', { name: 'Tiers, room types and exterior areas' })).toBeInTheDocument();
    expect(screen.getByText(/Essential: core items/)).toBeInTheDocument();
    expect(screen.getByText('Living room', { selector: 'li' })).toBeInTheDocument();
    expect(screen.getByText('inactive')).toBeInTheDocument();
    expect(screen.getByText('Porch', { selector: 'li' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Add room type' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Add area' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Add-ons' })).toHaveAttribute('href', '/admin/addons');
  });

  it('shows the error state when loading fails and forbidden / sign-in guards', async () => {
    const { unmount } = show(makeApi({ load: vi.fn().mockRejectedValue(new Error('x')) }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Could not load');
    unmount();
    const second = show(makeApi({ load: vi.fn().mockResolvedValue({ kind: 'forbidden' }) }));
    expect(await screen.findByText('Not permitted (403)')).toBeInTheDocument();
    second.unmount();
    show(makeApi({ load: vi.fn().mockResolvedValue({ kind: 'unauthenticated' }) }));
    expect(await screen.findByRole('link', { name: 'Staff sign-in' })).toBeInTheDocument();
  });

  it('edits a tier and shows the saved version', async () => {
    const api = makeApi();
    show(api);
    await userEvent.click(await screen.findByRole('button', { name: /Edit\s*Essential/ }));
    const name = screen.getByLabelText('Tier name');
    await userEvent.clear(name);
    await userEvent.type(name, 'Essential Plus');
    await userEvent.type(screen.getByLabelText('Quality rules'), 'Fresh greenery');
    await userEvent.click(screen.getByRole('button', { name: 'Save tier' }));
    expect(api.updateTier).toHaveBeenCalledWith('t1', { name: 'Essential Plus', description: 'core items', qualityRules: 'Fresh greenery' });
    expect(await screen.findByText(/Saved Essential Plus \(version 2\)/)).toBeInTheDocument();
    expect(screen.getByText(/Essential Plus: core items/)).toBeInTheDocument();
  });

  it('shows field errors for an invalid or duplicate tier name', async () => {
    const api = makeApi({ updateTier: vi.fn().mockResolvedValueOnce({ kind: 'invalid', errors: { name: 'Name is required.' } }).mockResolvedValueOnce({ kind: 'duplicate' }) });
    show(api);
    await userEvent.click(await screen.findByRole('button', { name: /Edit\s*Essential/ }));
    await userEvent.click(screen.getByRole('button', { name: 'Save tier' }));
    expect(await screen.findByText('Name is required.')).toBeInTheDocument();
    expect(screen.getByLabelText('Tier name')).toHaveAttribute('aria-invalid', 'true');
    await userEvent.click(screen.getByRole('button', { name: 'Save tier' }));
    expect(await screen.findByText('Another tier already uses this name.')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Cancel' }));
    expect(screen.queryByLabelText('Tier name')).not.toBeInTheDocument();
  });

  it('adds a room type and an area', async () => {
    const api = makeApi({ createArea: vi.fn().mockImplementation((_k, name) => Promise.resolve({ kind: 'ok', value: { id: 'n' + name, name, active: true, version: 1 } })) });
    show(api);
    await userEvent.click(await screen.findByRole('button', { name: 'Add room type' }));
    await userEvent.type(screen.getByLabelText('Name'), 'Bedroom');
    await userEvent.click(screen.getByRole('button', { name: 'Save' }));
    expect(api.createArea).toHaveBeenCalledWith('room-types', 'Bedroom');
    expect(await screen.findByText('Bedroom', { selector: 'li' })).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Add area' }));
    await userEvent.type(screen.getByLabelText('Name'), 'Yard');
    await userEvent.click(screen.getByRole('button', { name: 'Save' }));
    expect(api.createArea).toHaveBeenCalledWith('exterior-areas', 'Yard');
    expect(await screen.findByText('Yard', { selector: 'li' })).toBeInTheDocument();
  });

  it('shows duplicate and validation errors when adding', async () => {
    const api = makeApi({ createArea: vi.fn().mockResolvedValueOnce({ kind: 'duplicate' }).mockResolvedValueOnce({ kind: 'invalid', errors: { name: 'Name is required.' } }) });
    show(api);
    await userEvent.click(await screen.findByRole('button', { name: 'Add room type' }));
    await userEvent.type(screen.getByLabelText('Name'), 'Den');
    await userEvent.click(screen.getByRole('button', { name: 'Save' }));
    expect(await screen.findByText('A room type with this name already exists.')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Save' }));
    expect(await screen.findByText('Name is required.')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Cancel' }));
    expect(screen.queryByLabelText('Name')).not.toBeInTheDocument();
  });

  it('deactivates and activates a room type', async () => {
    const api = makeApi();
    show(api);
    await userEvent.click(await screen.findByRole('button', { name: /Deactivate\s*Living room/ }));
    expect(api.updateArea).toHaveBeenCalledWith('room-types', 'r1', { name: 'Living room', active: false });
    expect(await screen.findByText('Living room is now inactive.')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: /^Activate\s*Den/ }));
    expect(api.updateArea).toHaveBeenCalledWith('room-types', 'r2', { name: 'Den', active: true });
  });

  it('shows the in-use error state when a room type is used by a published package', async () => {
    show(makeApi({ updateArea: vi.fn().mockResolvedValue({ kind: 'inUse', packages: [{ id: 'p', name: 'Classic' }] }) }));
    await userEvent.click(await screen.findByRole('button', { name: /Deactivate\s*Living room/ }));
    const alert = await screen.findByRole('alert');
    expect(within(alert).getByText(/in use by a published package cannot be removed/)).toBeInTheDocument();
    expect(screen.getByText('Living room', { selector: 'li' })).toBeInTheDocument();
  });

  it('reports save failures and lost sessions', async () => {
    const { unmount } = show(makeApi({ updateTier: vi.fn().mockRejectedValue(new Error('boom')) }));
    await userEvent.click(await screen.findByRole('button', { name: /Edit\s*Essential/ }));
    await userEvent.click(screen.getByRole('button', { name: 'Save tier' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('We could not save the tier');
    unmount();
    show(makeApi({ updateArea: vi.fn().mockResolvedValue({ kind: 'forbidden' }) }));
    await userEvent.click(await screen.findByRole('button', { name: /Deactivate\s*Living room/ }));
    expect(await screen.findByText('Not permitted (403)')).toBeInTheDocument();
  });

  it('registers /admin/tiers and /admin/addons routes with navigation entries', () => {
    const paths = routes.map((r) => r.path);
    expect(paths).toContain('/admin/tiers');
    expect(paths).toContain('/admin/addons');
    expect(paths[0]).toBe('/admin/status');
  });
});

describe('defaultApi', () => {
  const signIn = () => sessionStorage.setItem(STAFF_SESSION_KEY, JSON.stringify({ accessToken: 't' }));
  const stubByPath = (map: Record<string, { status: number; body: unknown }>) =>
    vi.stubGlobal('fetch', vi.fn().mockImplementation((url: string) => {
      const r = map[url] ?? { status: 500, body: null };
      return Promise.resolve({ status: r.status, json: () => Promise.resolve(r.body) });
    }));
  const ok = {
    '/api/v1/admin/tiers': { status: 200, body: { tiers: data.tiers } },
    '/api/v1/admin/room-types': { status: 200, body: { roomTypes: data.roomTypes } },
    '/api/v1/admin/exterior-areas': { status: 200, body: { exteriorAreas: data.exteriorAreas } },
  };

  it('is unauthenticated without a session and loads all three lists with the bearer token', async () => {
    expect(await defaultApi.load()).toEqual({ kind: 'unauthenticated' });
    signIn();
    stubByPath(ok);
    expect(await defaultApi.load()).toEqual(data);
    expect(fetch).toHaveBeenCalledWith('/api/v1/admin/tiers', expect.objectContaining({ headers: expect.objectContaining({ Authorization: 'Bearer t' }) }));
  });

  it('maps load failures', async () => {
    signIn();
    stubByPath({ ...ok, '/api/v1/admin/room-types': { status: 403, body: {} } });
    expect(await defaultApi.load()).toEqual({ kind: 'forbidden' });
    stubByPath({ ...ok, '/api/v1/admin/tiers': { status: 401, body: {} } });
    expect(await defaultApi.load()).toEqual({ kind: 'unauthenticated' });
    stubByPath({ ...ok, '/api/v1/admin/tiers': { status: 500, body: {} } });
    await expect(defaultApi.load()).rejects.toThrow();
  });

  it('maps write statuses', async () => {
    signIn();
    const input = { name: 'n', description: '', qualityRules: '' };
    const stub = (status: number, body: unknown) => vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ status, json: () => Promise.resolve(body) }));
    stub(200, data.tiers[0]);
    expect(await defaultApi.updateTier('t1', input)).toEqual({ kind: 'ok', value: data.tiers[0] });
    stub(201, data.roomTypes[0]);
    expect(await defaultApi.createArea('room-types', 'x')).toEqual({ kind: 'ok', value: data.roomTypes[0] });
    expect(fetch).toHaveBeenCalledWith('/api/v1/admin/room-types', expect.objectContaining({ method: 'POST' }));
    stub(422, {});
    expect(await defaultApi.createArea('exterior-areas', 'x')).toEqual({ kind: 'duplicate' });
    stub(409, { packages: [{ id: 'p', name: 'C' }] });
    expect(await defaultApi.updateArea('room-types', 'r1', { name: 'x', active: false })).toEqual({ kind: 'inUse', packages: [{ id: 'p', name: 'C' }] });
    stub(400, { errors: { name: 'bad' } });
    expect(await defaultApi.updateTier('t1', input)).toEqual({ kind: 'invalid', errors: { name: 'bad' } });
    stub(404, {});
    expect(await defaultApi.updateTier('t1', input)).toEqual({ kind: 'notfound' });
    stub(403, {});
    expect(await defaultApi.updateTier('t1', input)).toEqual({ kind: 'forbidden' });
    stub(401, {});
    expect(await defaultApi.updateTier('t1', input)).toEqual({ kind: 'unauthenticated' });
    stub(500, {});
    await expect(defaultApi.updateTier('t1', input)).rejects.toThrow();
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ status: 404, json: () => Promise.reject(new Error('no json')) }));
    expect(await defaultApi.updateTier('t1', input)).toEqual({ kind: 'notfound' });
  });
});
