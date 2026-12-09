import { render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { routes } from '../routes/registry';
import { Items, defaultApi, type ItemDto, type ItemsApi } from './Items';
import { STAFF_SESSION_KEY } from './StaffSignIn';

afterEach(() => {
  vi.unstubAllGlobals();
  sessionStorage.clear();
});

export const wreath: ItemDto = { id: 'i1', sku: 'WREATH-01', name: 'Wreath', category: 'Door', unit: 'each', description: null, imageUrl: null, imageAlt: null, active: true, version: 1 };

export const makeApi = (over: Partial<ItemsApi> = {}): ItemsApi => ({
  load: vi.fn().mockResolvedValue({ kind: 'ok', items: [wreath, { ...wreath, id: 'i2', sku: 'OLD-1', name: 'Old', active: false }] }),
  get: vi.fn().mockResolvedValue({ kind: 'ok', item: wreath }),
  create: vi.fn().mockResolvedValue({ kind: 'ok', item: wreath }),
  update: vi.fn().mockResolvedValue({ kind: 'ok', item: wreath }),
  ...over,
});

const show = (api: ItemsApi) => render(<MemoryRouter><Items api={api} /></MemoryRouter>);

describe('Items (SCR-051)', () => {
  it('shows the loading state first', () => {
    show(makeApi({ load: () => new Promise(() => {}) }));
    expect(screen.getByRole('status')).toHaveAttribute('aria-busy', 'true');
  });

  it('shows the default state with rows, status tags and edit/new links', async () => {
    show(makeApi());
    expect(await screen.findByRole('heading', { name: 'Catalog items' })).toBeInTheDocument();
    expect(screen.getByRole('row', { name: /Wreath WREATH-01 Door each active/ })).toBeInTheDocument();
    expect(screen.getByText('retired')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'New item' })).toHaveAttribute('href', '/admin/items/new');
    expect(screen.getByRole('link', { name: /^Edit\s*Wreath$/ })).toHaveAttribute('href', '/admin/items/i1');
  });

  it('shows the empty state with a New item action', async () => {
    show(makeApi({ load: vi.fn().mockResolvedValue({ kind: 'ok', items: [] }) }));
    expect(await screen.findByText('No catalog items yet')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'New item' })).toBeInTheDocument();
  });

  it('shows the error state when loading fails', async () => {
    show(makeApi({ load: vi.fn().mockRejectedValue(new Error('x')) }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Could not load items.');
  });

  it('shows forbidden and sign-in states', async () => {
    const { unmount } = show(makeApi({ load: vi.fn().mockResolvedValue({ kind: 'forbidden' }) }));
    expect(await screen.findByText('Not permitted (403)')).toBeInTheDocument();
    unmount();
    show(makeApi({ load: vi.fn().mockResolvedValue({ kind: 'unauthenticated' }) }));
    expect(await screen.findByRole('link', { name: 'Staff sign-in' })).toBeInTheDocument();
  });

  it('registers routes after locations so the default redirect is unchanged', () => {
    const paths = routes.map((r) => r.path);
    expect(paths).toContain('/admin/items');
    expect(paths[0]).toBe('/admin/status');
  });
});

describe('defaultApi', () => {
  const stub = (status: number, body: unknown) =>
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ status, json: () => Promise.resolve(body) }));
  const signIn = () => sessionStorage.setItem(STAFF_SESSION_KEY, JSON.stringify({ accessToken: 't' }));
  const input = { sku: 'a', name: 'n', category: 'Door', unit: 'each', description: '', imageUrl: '', imageAlt: '' };

  it('returns unauthenticated without a session and sends the bearer token with one', async () => {
    expect(await defaultApi.load()).toEqual({ kind: 'unauthenticated' });
    signIn();
    stub(200, { items: [wreath] });
    expect(await defaultApi.load()).toEqual({ kind: 'ok', items: [wreath] });
    expect(fetch).toHaveBeenCalledWith('/api/v1/admin/items', expect.objectContaining({ headers: expect.objectContaining({ Authorization: 'Bearer t' }) }));
  });

  it('maps load statuses', async () => {
    signIn();
    stub(403, {});
    expect(await defaultApi.load()).toEqual({ kind: 'forbidden' });
    stub(500, {});
    await expect(defaultApi.load()).rejects.toThrow();
  });

  it('maps get statuses', async () => {
    signIn();
    stub(200, wreath);
    expect(await defaultApi.get('i1')).toEqual({ kind: 'ok', item: wreath });
    stub(404, {});
    expect(await defaultApi.get('i1')).toEqual({ kind: 'notfound' });
    stub(403, {});
    expect(await defaultApi.get('i1')).toEqual({ kind: 'forbidden' });
    stub(401, {});
    expect(await defaultApi.get('i1')).toEqual({ kind: 'unauthenticated' });
    stub(500, {});
    await expect(defaultApi.get('i1')).rejects.toThrow();
  });

  it('maps save statuses including SKU_EXISTS and ITEM_IN_USE', async () => {
    signIn();
    stub(201, wreath);
    expect(await defaultApi.create(input)).toEqual({ kind: 'ok', item: wreath });
    stub(422, { code: 'SKU_EXISTS' });
    expect(await defaultApi.create(input)).toEqual({ kind: 'skuExists' });
    stub(409, { code: 'ITEM_IN_USE', packages: [{ id: 'p', name: 'Classic' }] });
    expect(await defaultApi.update('i1', input)).toEqual({ kind: 'inUse', packages: [{ id: 'p', name: 'Classic' }] });
    stub(400, { errors: { name: 'x' } });
    expect(await defaultApi.update('i1', input)).toEqual({ kind: 'invalid', errors: { name: 'x' } });
    stub(404, {});
    expect(await defaultApi.update('i1', input)).toEqual({ kind: 'notfound' });
    stub(403, {});
    expect(await defaultApi.update('i1', input)).toEqual({ kind: 'forbidden' });
    stub(401, {});
    expect(await defaultApi.update('i1', input)).toEqual({ kind: 'unauthenticated' });
    stub(500, {});
    await expect(defaultApi.update('i1', input)).rejects.toThrow();
  });

  it('survives a non-JSON body', async () => {
    signIn();
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ status: 404, json: () => Promise.reject(new Error('no json')) }));
    expect(await defaultApi.get('i1')).toEqual({ kind: 'notfound' });
  });
});
