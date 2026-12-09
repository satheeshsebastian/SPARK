import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { routes } from '../routes/registry';
import { PricingAdmin, defaultApi, dollars, longDate, parseDollars, type PricingApi, type PricingConfigDto } from './PricingAdmin';
import { STAFF_SESSION_KEY } from './StaffSignIn';

afterEach(() => {
  vi.unstubAllGlobals();
  sessionStorage.clear();
});

const cfg: PricingConfigDto = {
  version: 12,
  effectiveFrom: '2026-12-01',
  giftTerms: 'Gifts are non-refundable once sent.',
  discountCapPct: 20,
  addOnPrices: [{ addOnId: 'a1', price: 4500 }],
  fees: [{ code: 'SERVICE_FEE', amount: 1500 }],
  discountEligibility: [],
  loyaltyRates: [],
};

const addOns = [{ id: 'a1', name: 'Garland', price: 4000 }, { id: 'a2', name: 'Wreath', price: 2500 }];

const makeApi = (over: Partial<PricingApi> = {}): PricingApi => ({
  load: vi.fn().mockResolvedValue({ kind: 'ok', value: { view: { active: cfg, versions: [{ version: 12, effectiveFrom: '2026-12-01' }] }, addOns } }),
  save: vi.fn().mockResolvedValue({ kind: 'ok', config: { ...cfg, version: 13 }, auditEntryId: 'e1' }),
  ...over,
});

const show = (api: PricingApi) => render(<MemoryRouter><PricingAdmin api={api} /></MemoryRouter>);

describe('PricingAdmin (SCR-057)', () => {
  it('shows the loading state first', () => {
    show(makeApi({ load: () => new Promise(() => {}) }));
    expect(screen.getByRole('status')).toHaveAttribute('aria-busy', 'true');
  });

  it('shows the default state with the active version, prices and gift terms', async () => {
    show(makeApi());
    expect(await screen.findByRole('heading', { name: 'Prices and gift terms' })).toBeInTheDocument();
    expect(screen.getByText('Add-on and fee prices (active version 12)')).toBeInTheDocument();
    expect(screen.getByRole('row', { name: /Garland \$40\.00/ })).toBeInTheDocument();
    expect(screen.getByRole('row', { name: /Wreath \$25\.00/ })).toBeInTheDocument();
    expect(screen.getByRole('row', { name: /SERVICE_FEE \$15\.00/ })).toBeInTheDocument();
    expect(screen.getByLabelText('Gift terms text')).toHaveValue('Gifts are non-refundable once sent.');
  });

  it('shows the forbidden state', async () => {
    show(makeApi({ load: vi.fn().mockResolvedValue({ kind: 'forbidden' }) }));
    expect(await screen.findByText('Not permitted (403)')).toBeInTheDocument();
    expect(screen.getByText('Only a Central Admin can change prices.')).toBeInTheDocument();
  });

  it('shows sign-in and error states', async () => {
    const { unmount } = show(makeApi({ load: vi.fn().mockResolvedValue({ kind: 'unauthenticated' }) }));
    expect(await screen.findByRole('link', { name: 'Staff sign-in' })).toBeInTheDocument();
    unmount();
    show(makeApi({ load: vi.fn().mockRejectedValue(new Error('x')) }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Could not load prices.');
  });

  it('saves a new version and confirms that confirmed orders keep their prices (AC-087, AC-088)', async () => {
    const api = makeApi();
    show(api);
    await screen.findByLabelText('Gift terms text');
    fireEvent.change(screen.getByLabelText('New version effective date'), { target: { value: '2027-01-02' } });
    fireEvent.change(screen.getByLabelText('Garland price (USD)'), { target: { value: '50.00' } });
    fireEvent.change(screen.getByLabelText('Gift terms text'), { target: { value: 'New terms' } });
    await userEvent.click(screen.getByRole('button', { name: 'Save new version' }));
    expect(await screen.findByRole('status')).toHaveTextContent(
      'Version 13 saved, effective Jan 2, 2027. Confirmed orders keep their original prices and terms. Audit entry created.',
    );
    expect(api.save).toHaveBeenCalledWith({
      effectiveFrom: '2027-01-02',
      giftTerms: 'New terms',
      addOnPrices: [{ addOnId: 'a1', price: 5000 }, { addOnId: 'a2', price: 2500 }],
      fees: [{ code: 'SERVICE_FEE', amount: 1500 }],
    });
  });

  it('adds a new fee', async () => {
    const api = makeApi();
    show(api);
    await screen.findByLabelText('New fee code');
    await userEvent.type(screen.getByLabelText('New fee code'), 'rush_fee');
    await userEvent.type(screen.getByLabelText('New fee amount (USD)'), '9.5');
    await userEvent.click(screen.getByRole('button', { name: 'Save new version' }));
    await screen.findByRole('status');
    expect(vi.mocked(api.save).mock.calls[0][0].fees).toContainEqual({ code: 'RUSH_FEE', amount: 950 });
  });

  it.each([
    ['Garland price (USD)', 'abc', 'Enter a price above zero for Garland'],
    ['SERVICE_FEE (USD)', '-1', 'Enter an amount for SERVICE_FEE'],
    ['New version effective date', '', 'Enter the effective date.'],
  ])('blocks invalid %s client side', async (label, value, text) => {
    const api = makeApi();
    show(api);
    await screen.findByLabelText(label);
    fireEvent.change(screen.getByLabelText(label), { target: { value } });
    await userEvent.click(screen.getByRole('button', { name: 'Save new version' }));
    expect(await screen.findByRole('alert')).toHaveTextContent(text);
    expect(api.save).not.toHaveBeenCalled();
  });

  it('blocks a half-filled new fee', async () => {
    const api = makeApi();
    show(api);
    await userEvent.type(await screen.findByLabelText('New fee code'), 'BAD CODE');
    await userEvent.click(screen.getByRole('button', { name: 'Save new version' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Enter a fee code like SERVICE_FEE');
    expect(api.save).not.toHaveBeenCalled();
  });

  it.each([
    [{ kind: 'invalid', errors: { giftTerms: 'Use at most 2000 characters.' } }, 'Use at most 2000 characters.'],
    [{ kind: 'forbidden' }, 'You do not have permission'],
    [{ kind: 'unauthenticated' }, 'Your session has expired'],
    [{ kind: 'rateOrder', message: 'order' }, 'order'],
  ])('shows the server outcome %j as an alert', async (result, text) => {
    show(makeApi({ save: vi.fn().mockResolvedValue(result) }));
    await screen.findByLabelText('Gift terms text');
    await userEvent.click(screen.getByRole('button', { name: 'Save new version' }));
    expect(await screen.findByRole('alert')).toHaveTextContent(text);
  });

  it('shows an alert when saving throws and re-enables the button', async () => {
    show(makeApi({ save: vi.fn().mockRejectedValue(new Error('x')) }));
    await screen.findByLabelText('Gift terms text');
    await userEvent.click(screen.getByRole('button', { name: 'Save new version' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Could not save the prices.');
    await waitFor(() => expect(screen.getByRole('button', { name: 'Save new version' })).toBeEnabled());
  });

  it('registers the four pricing routes after locations so the default redirect is unchanged', () => {
    const paths = routes.map((r) => r.path);
    expect(paths).toEqual(expect.arrayContaining(['/admin/pricing', '/admin/discounts', '/admin/loyalty', '/admin/audit']));
    expect(paths[0]).toBe('/admin/status');
  });
});

describe('helpers', () => {
  it('parses dollars to minor units', () => {
    expect(parseDollars('45', false)).toBe(4500);
    expect(parseDollars('45.5', false)).toBe(4550);
    expect(parseDollars('0', false)).toBeNull();
    expect(parseDollars('0', true)).toBe(0);
    expect(parseDollars('1.234', true)).toBeNull();
    expect(parseDollars('x', true)).toBeNull();
    expect(dollars(4550)).toBe('45.50');
    expect(longDate('2027-01-02')).toBe('Jan 2, 2027');
  });
});

describe('defaultApi', () => {
  const stubAll = (map: Record<string, { status: number; body: unknown }>) =>
    vi.stubGlobal('fetch', vi.fn((url: string) => {
      const hit = map[url] ?? { status: 500, body: {} };
      return Promise.resolve({ status: hit.status, json: () => Promise.resolve(hit.body) });
    }));
  const signIn = () => sessionStorage.setItem(STAFF_SESSION_KEY, JSON.stringify({ accessToken: 't' }));
  const view = { active: cfg, versions: [] };

  it('is unauthenticated without a session', async () => {
    expect(await defaultApi.load()).toEqual({ kind: 'unauthenticated' });
  });

  it('loads the config with add-on names and sends the bearer token', async () => {
    signIn();
    stubAll({
      '/api/v1/admin/pricing/config': { status: 200, body: view },
      '/api/v1/admin/addons': { status: 200, body: { addOns: [{ id: 'a1', catalogItemId: 'i1', price: 4000 }, { id: 'a2', catalogItemId: 'gone', price: 100 }] } },
      '/api/v1/admin/items': { status: 200, body: { items: [{ id: 'i1', name: 'Garland' }] } },
    });
    expect(await defaultApi.load()).toEqual({
      kind: 'ok',
      value: { view, addOns: [{ id: 'a1', name: 'Garland', price: 4000 }, { id: 'a2', name: 'Add-on', price: 100 }] },
    });
    expect(fetch).toHaveBeenCalledWith('/api/v1/admin/pricing/config', expect.objectContaining({ headers: expect.objectContaining({ Authorization: 'Bearer t' }) }));
  });

  it('maps load statuses', async () => {
    signIn();
    stubAll({ '/api/v1/admin/pricing/config': { status: 403, body: {} } });
    expect(await defaultApi.load()).toEqual({ kind: 'forbidden' });
    stubAll({ '/api/v1/admin/pricing/config': { status: 401, body: {} } });
    expect(await defaultApi.load()).toEqual({ kind: 'unauthenticated' });
    stubAll({ '/api/v1/admin/pricing/config': { status: 500, body: {} } });
    await expect(defaultApi.load()).rejects.toThrow();
    stubAll({ '/api/v1/admin/pricing/config': { status: 200, body: view } });
    await expect(defaultApi.load()).rejects.toThrow();
  });

  it('puts the body and maps save statuses', async () => {
    signIn();
    const put = (status: number, body: unknown) => vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ status, json: () => Promise.resolve(body) }));
    put(200, { config: cfg, auditEntryId: 'e1' });
    expect(await defaultApi.save({ effectiveFrom: '2027-01-02', giftTerms: 'x' })).toEqual({ kind: 'ok', config: cfg, auditEntryId: 'e1' });
    const init = (fetch as unknown as ReturnType<typeof vi.fn>).mock.calls[0][1] as { method: string; body: string };
    expect(init.method).toBe('PUT');
    expect(JSON.parse(init.body)).toEqual({ effectiveFrom: '2027-01-02', giftTerms: 'x' });
    put(400, { errors: { a: 'b' } });
    expect(await defaultApi.save({ effectiveFrom: 'x' })).toEqual({ kind: 'invalid', errors: { a: 'b' } });
    put(422, { message: 'order' });
    expect(await defaultApi.save({ effectiveFrom: 'x' })).toEqual({ kind: 'rateOrder', message: 'order' });
    put(403, {});
    expect(await defaultApi.save({ effectiveFrom: 'x' })).toEqual({ kind: 'forbidden' });
    put(401, {});
    expect(await defaultApi.save({ effectiveFrom: 'x' })).toEqual({ kind: 'unauthenticated' });
    put(500, {});
    await expect(defaultApi.save({ effectiveFrom: 'x' })).rejects.toThrow();
  });

  it('survives a non-JSON body', async () => {
    signIn();
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ status: 403, json: () => Promise.reject(new Error('no json')) }));
    expect(await defaultApi.save({ effectiveFrom: 'x' })).toEqual({ kind: 'forbidden' });
  });
});
