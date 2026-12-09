import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { AddOnsAdmin, defaultApi, money, parseMoney, type AddOnDto, type AddOnsApi, type AddOnsLoad } from './AddOnsAdmin';
import { STAFF_SESSION_KEY } from './StaffSignIn';

afterEach(() => {
  vi.unstubAllGlobals();
  sessionStorage.clear();
});

const PKG = '11111111-1111-4111-8111-111111111111';
const wreath: AddOnDto = { id: 'a1', catalogItemId: 'i1', price: 4500, maxQuantity: 4, packageIds: [PKG], active: true, version: 1 };
const items = [
  { id: 'i1', name: 'Extra wreath', active: true },
  { id: 'i2', name: 'Light timer', active: true },
  { id: 'i3', name: 'Old candle', active: false },
];
const loaded = (addOns: AddOnDto[]): AddOnsLoad => ({ kind: 'ok', addOns, items });

const makeApi = (over: Partial<AddOnsApi> = {}): AddOnsApi => ({
  load: vi.fn().mockResolvedValue(loaded([wreath])),
  create: vi.fn().mockImplementation((input) => Promise.resolve({ kind: 'ok', value: { ...input, id: 'new', active: true, version: 1 } })),
  update: vi.fn().mockImplementation((id, input) => Promise.resolve({ kind: 'ok', value: { ...wreath, ...input, id, version: 2 } })),
  ...over,
});

const show = (api: AddOnsApi) => render(<MemoryRouter><AddOnsAdmin api={api} /></MemoryRouter>);

describe('money helpers', () => {
  it('formats and parses minor units', () => {
    expect(money(4500)).toBe('$45.00');
    expect(parseMoney('45')).toBe(4500);
    expect(parseMoney('$45.5')).toBe(4550);
    expect(parseMoney('0.05')).toBe(5);
    expect(parseMoney('0')).toBeNull();
    expect(parseMoney('abc')).toBeNull();
    expect(parseMoney('-3')).toBeNull();
  });
});

describe('AddOnsAdmin (SCR-056)', () => {
  it('shows loading first', () => {
    show(makeApi({ load: () => new Promise(() => {}) }));
    expect(screen.getByRole('status')).toHaveAttribute('aria-busy', 'true');
  });

  it('shows the default state table with price, max quantity, packages and status', async () => {
    show(makeApi());
    expect(await screen.findByRole('heading', { name: 'Add-ons' })).toBeInTheDocument();
    expect(screen.getByRole('row', { name: /Extra wreath \$45\.00 4 1 package active/ })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'New add-on' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Seasons and booking windows' })).toHaveAttribute('href', '/admin/seasons');
  });

  it('shows the empty state with a New add-on action', async () => {
    show(makeApi({ load: vi.fn().mockResolvedValue(loaded([])) }));
    expect(await screen.findByText('No add-ons yet')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'New add-on' }));
    expect(screen.getByRole('form', { name: 'New add-on' })).toBeInTheDocument();
  });

  it('shows error, forbidden and sign-in states', async () => {
    const a = show(makeApi({ load: vi.fn().mockRejectedValue(new Error('x')) }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Could not load add-ons.');
    a.unmount();
    const b = show(makeApi({ load: vi.fn().mockResolvedValue({ kind: 'forbidden' }) }));
    expect(await screen.findByText('Not permitted (403)')).toBeInTheDocument();
    b.unmount();
    show(makeApi({ load: vi.fn().mockResolvedValue({ kind: 'unauthenticated' }) }));
    expect(await screen.findByRole('link', { name: 'Staff sign-in' })).toBeInTheDocument();
  });

  it('creates an add-on converting dollars to cents and offering only unused active items', async () => {
    const api = makeApi();
    show(api);
    await userEvent.click(await screen.findByRole('button', { name: 'New add-on' }));
    const select = screen.getByLabelText('Catalog item');
    expect(Array.from((select as HTMLSelectElement).options).map((o) => o.text)).toEqual(['Light timer']);
    await userEvent.type(screen.getByLabelText('Price (USD)'), '25');
    await userEvent.clear(screen.getByLabelText('Maximum quantity'));
    await userEvent.type(screen.getByLabelText('Maximum quantity'), '3');
    await userEvent.type(screen.getByLabelText(/Allowed package ids/), PKG);
    await userEvent.click(screen.getByRole('button', { name: 'Save add-on' }));
    expect(api.create).toHaveBeenCalledWith({ catalogItemId: 'i2', price: 2500, maxQuantity: 3, packageIds: [PKG] });
    expect(await screen.findByText(/Saved add-on Light timer \(version 1\)/)).toBeInTheDocument();
    expect(screen.getByRole('row', { name: /Light timer \$25\.00 3 1 package active/ })).toBeInTheDocument();
  });

  it('validates price, quantity and package ids client-side without calling the API', async () => {
    const api = makeApi();
    show(api);
    await userEvent.click(await screen.findByRole('button', { name: 'New add-on' }));
    await userEvent.clear(screen.getByLabelText('Maximum quantity'));
    await userEvent.type(screen.getByLabelText('Maximum quantity'), '0');
    await userEvent.type(screen.getByLabelText(/Allowed package ids/), 'not-an-id');
    await userEvent.click(screen.getByRole('button', { name: 'Save add-on' }));
    expect(await screen.findByText(/Enter a price greater than zero/)).toBeInTheDocument();
    expect(screen.getByText(/Maximum quantity must be between 1 and 99/)).toBeInTheDocument();
    expect(screen.getByText(/Package ids must be valid/)).toBeInTheDocument();
    expect(screen.getByLabelText('Price (USD)')).toHaveAttribute('aria-invalid', 'true');
    expect(api.create).not.toHaveBeenCalled();
  });

  it('edits an add-on and can deactivate it', async () => {
    const api = makeApi();
    show(api);
    await userEvent.click(await screen.findByRole('button', { name: /Edit\s*Extra wreath/ }));
    expect(screen.getByLabelText('Catalog item')).toBeDisabled();
    const price = screen.getByLabelText('Price (USD)');
    expect(price).toHaveValue('45.00');
    await userEvent.clear(price);
    await userEvent.type(price, '50');
    await userEvent.click(screen.getByLabelText(/Active \(clear to stop offering\)/));
    await userEvent.click(screen.getByRole('button', { name: 'Save add-on' }));
    expect(api.update).toHaveBeenCalledWith('a1', { catalogItemId: 'i1', price: 5000, maxQuantity: 4, packageIds: [PKG], active: false });
    expect(await screen.findByText(/version 2/)).toBeInTheDocument();
    expect(screen.getByText('inactive')).toBeInTheDocument();
  });

  it('shows server-side validation, duplicate, not-found, failure and session errors', async () => {
    const create = vi.fn()
      .mockResolvedValueOnce({ kind: 'invalid', errors: { price: 'Price must be greater than zero (in cents).' } })
      .mockResolvedValueOnce({ kind: 'duplicate' })
      .mockResolvedValueOnce({ kind: 'notfound' })
      .mockRejectedValueOnce(new Error('boom'))
      .mockResolvedValueOnce({ kind: 'forbidden' });
    show(makeApi({ create }));
    await userEvent.click(await screen.findByRole('button', { name: 'New add-on' }));
    await userEvent.type(screen.getByLabelText('Price (USD)'), '10');
    const save = () => userEvent.click(screen.getByRole('button', { name: 'Save add-on' }));
    await save();
    expect(await screen.findByText('Price must be greater than zero (in cents).')).toBeInTheDocument();
    await save();
    expect(await screen.findByText('An add-on for this catalog item already exists.')).toBeInTheDocument();
    await save();
    expect(await screen.findByText('This add-on no longer exists.')).toBeInTheDocument();
    await save();
    expect(await screen.findByText(/We could not save the add-on/)).toBeInTheDocument();
    await save();
    expect(await screen.findByText('Not permitted (403)')).toBeInTheDocument();
  });

  it('cancels the form and handles no available catalog items', async () => {
    show(makeApi({ load: vi.fn().mockResolvedValue({ kind: 'ok', addOns: [wreath], items: [items[0]] }) }));
    await userEvent.click(await screen.findByRole('button', { name: 'New add-on' }));
    expect(screen.getByText('No catalog items available')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Cancel' }));
    expect(screen.queryByRole('form', { name: 'New add-on' })).not.toBeInTheDocument();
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
    '/api/v1/admin/addons': { status: 200, body: { addOns: [wreath] } },
    '/api/v1/admin/items': { status: 200, body: { items: [{ id: 'i1', name: 'Extra wreath', active: true, sku: 'X' }] } },
  };
  const input = { catalogItemId: 'i1', price: 100, maxQuantity: 1, packageIds: [] };

  it('is unauthenticated without a session and loads add-ons and item names', async () => {
    expect(await defaultApi.load()).toEqual({ kind: 'unauthenticated' });
    signIn();
    stubByPath(ok);
    expect(await defaultApi.load()).toEqual({ kind: 'ok', addOns: [wreath], items: [{ id: 'i1', name: 'Extra wreath', active: true }] });
  });

  it('maps load failures', async () => {
    signIn();
    stubByPath({ ...ok, '/api/v1/admin/items': { status: 403, body: {} } });
    expect(await defaultApi.load()).toEqual({ kind: 'forbidden' });
    stubByPath({ ...ok, '/api/v1/admin/addons': { status: 401, body: {} } });
    expect(await defaultApi.load()).toEqual({ kind: 'unauthenticated' });
    stubByPath({ ...ok, '/api/v1/admin/addons': { status: 500, body: {} } });
    await expect(defaultApi.load()).rejects.toThrow();
  });

  it('creates with POST and updates with PUT', async () => {
    signIn();
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ status: 201, json: () => Promise.resolve(wreath) }));
    expect(await defaultApi.create(input)).toEqual({ kind: 'ok', value: wreath });
    expect(fetch).toHaveBeenCalledWith('/api/v1/admin/addons', expect.objectContaining({ method: 'POST' }));
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ status: 422, json: () => Promise.resolve({ code: 'ADDON_EXISTS' }) }));
    expect(await defaultApi.update('a1', input)).toEqual({ kind: 'duplicate' });
    expect(fetch).toHaveBeenCalledWith('/api/v1/admin/addons/a1', expect.objectContaining({ method: 'PUT' }));
  });
});
