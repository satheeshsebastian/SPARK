import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { routes } from '../routes/registry';
import { Locations, defaultApi, zoneLabel, type LocationDto, type LocationsApi } from './Locations';
import { STAFF_SESSION_KEY } from './StaffSignIn';

afterEach(() => {
  vi.unstubAllGlobals();
  sessionStorage.clear();
});

const dallas: LocationDto = { id: 'd1', name: 'Dallas-Fort Worth', timeZone: 'America/Chicago', postalCodes: ['75074', '75201', '75204', '75206'], defaultCapacity: 6, active: true };
const columbus: LocationDto = { id: 'c1', name: 'Columbus', timeZone: 'America/New_York', postalCodes: ['43215'], defaultCapacity: 3, active: true };

const makeApi = (over: Partial<LocationsApi> = {}): LocationsApi => ({
  load: vi.fn().mockResolvedValue({ kind: 'ok', items: [dallas, columbus] }),
  create: vi.fn().mockResolvedValue({ kind: 'ok', location: { ...dallas, id: 'a1', name: 'Austin' } }),
  update: vi.fn().mockResolvedValue({ kind: 'ok', location: { ...columbus, active: false } }),
  ...over,
});

const show = (api: LocationsApi) => render(<MemoryRouter><Locations api={api} /></MemoryRouter>);

describe('Locations (SCR-047)', () => {
  it('shows the loading state first', () => {
    show(makeApi({ load: () => new Promise(() => {}) }));
    expect(screen.getByRole('status')).toHaveAttribute('aria-busy', 'true');
  });

  it('shows the default state: table with status tags, truncated ZIPs and the add form', async () => {
    show(makeApi());
    expect(await screen.findByRole('heading', { name: 'Locations' })).toBeInTheDocument();
    const row = screen.getByRole('row', { name: /Dallas-Fort Worth/ });
    expect(within(row).getByText('75074, 75201, 75204, ...')).toBeInTheDocument();
    expect(within(row).getByText('6 visits')).toBeInTheDocument();
    expect(within(row).getByText('Active')).toBeInTheDocument();
    expect(screen.getByLabelText('Service-area ZIP codes')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Capacity and service areas' })).toHaveAttribute('href', '/admin/capacity');
  });

  it('filters by the scope selector', async () => {
    const user = userEvent.setup();
    show(makeApi());
    await screen.findByRole('table');
    await user.selectOptions(screen.getByLabelText('Location'), 'c1');
    expect(screen.queryByRole('row', { name: /Dallas/ })).not.toBeInTheDocument();
    expect(screen.getByRole('row', { name: /Columbus/ })).toBeInTheDocument();
  });

  it('saves a location with the entered fields and confirms (AC-011)', async () => {
    const user = userEvent.setup();
    const api = makeApi();
    show(api);
    await screen.findByRole('table');
    await user.type(screen.getByLabelText('Name'), ' Austin ');
    await user.selectOptions(screen.getByLabelText('Time zone'), 'America/Chicago');
    await user.type(screen.getByLabelText('Service-area ZIP codes'), '78701, 78702');
    await user.clear(screen.getByLabelText('Default capacity per day'));
    await user.type(screen.getByLabelText('Default capacity per day'), '4');
    await user.click(screen.getByRole('button', { name: 'Save location' }));

    expect(await screen.findByText(/Austin saved. Its ZIP codes now drive availability./)).toBeInTheDocument();
    expect(api.create).toHaveBeenCalledWith({ name: 'Austin', timeZone: 'America/Chicago', postalCodes: ['78701', '78702'], defaultCapacity: 4 });
    expect(api.load).toHaveBeenCalledTimes(2);
  });

  it('shows the overlap state with field error on 422 AREA_OVERLAP (AC-011)', async () => {
    const user = userEvent.setup();
    show(makeApi({ create: vi.fn().mockResolvedValue({ kind: 'overlap', postalCode: '75074', locationName: 'Dallas-Fort Worth' }) }));
    await screen.findByRole('table');
    await user.type(screen.getByLabelText('Service-area ZIP codes'), '75074');
    await user.click(screen.getByRole('button', { name: 'Save location' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('422 AREA_OVERLAP. ZIP 75074 already belongs to the active location Dallas-Fort Worth');
    const zip = screen.getByLabelText('Service-area ZIP codes');
    expect(zip).toHaveAttribute('aria-invalid', 'true');
    expect(screen.getByText('ZIP 75074 is already served by Dallas-Fort Worth.')).toBeInTheDocument();
    expect(zip.getAttribute('aria-describedby')).toContain('-zip-e');
  });

  it('shows server validation errors on the fields', async () => {
    const user = userEvent.setup();
    show(makeApi({ create: vi.fn().mockResolvedValue({ kind: 'invalid', errors: { name: 'Name is required.', defaultCapacity: 'Bad capacity.', postalCodes: 'Bad zip.' } }) }));
    await screen.findByRole('table');
    await user.click(screen.getByRole('button', { name: 'Save location' }));
    expect(await screen.findByText('Name is required.')).toBeInTheDocument();
    expect(screen.getByText('Bad capacity.')).toBeInTheDocument();
    expect(screen.getByText('Bad zip.')).toBeInTheDocument();
  });

  it('deactivates a location and shows the deactivated state (AC-013)', async () => {
    const user = userEvent.setup();
    const api = makeApi();
    show(api);
    await screen.findByRole('table');
    await user.click(screen.getByRole('button', { name: 'Deactivate Columbus' }));
    expect(await screen.findByRole('status')).toHaveTextContent('Columbus deactivated. New bookings in its service area are no longer available. Existing confirmed orders are unchanged.');
    expect(api.update).toHaveBeenCalledWith('c1', expect.objectContaining({ active: false, name: 'Columbus' }));
  });

  it('lists inactive locations with a danger tag and no deactivate button', async () => {
    show(makeApi({ load: vi.fn().mockResolvedValue({ kind: 'ok', items: [{ ...columbus, active: false }] }) }));
    const row = await screen.findByRole('row', { name: /Columbus/ });
    expect(within(row).getByText('Inactive')).toBeInTheDocument();
    expect(within(row).queryByRole('button')).not.toBeInTheDocument();
    expect(screen.getByText(/not serviceable for new bookings/)).toBeInTheDocument();
  });

  it('shows the empty state', async () => {
    show(makeApi({ load: vi.fn().mockResolvedValue({ kind: 'ok', items: [] }) }));
    expect(await screen.findByRole('heading', { name: 'No locations yet' })).toBeInTheDocument();
    expect(screen.getByText('Add a location to start taking bookings.')).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Save location' })).toBeInTheDocument();
  });

  it('shows forbidden (403) without location data (AC-012)', async () => {
    show(makeApi({ load: vi.fn().mockResolvedValue({ kind: 'forbidden' }) }));
    expect(await screen.findByRole('heading', { name: 'Not permitted (403)' })).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });

  it('asks unauthenticated users to sign in and reports load errors', async () => {
    const { unmount } = show(makeApi({ load: vi.fn().mockResolvedValue({ kind: 'unauthenticated' }) }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Sign in to manage locations');
    unmount();
    show(makeApi({ load: vi.fn().mockRejectedValue(new Error('x')) }));
    expect(await screen.findByRole('alert')).toHaveTextContent('could not load');
  });

  it('shows a retryable error when saving or deactivating fails, and routes a mid-session 403', async () => {
    const user = userEvent.setup();
    const api = makeApi({ create: vi.fn().mockRejectedValue(new Error('x')), update: vi.fn().mockRejectedValue(new Error('x')) });
    show(api);
    await screen.findByRole('table');
    await user.click(screen.getByRole('button', { name: 'Save location' }));
    expect(await screen.findByText(/could not save the location/)).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Deactivate Columbus' }));
    expect(await screen.findByText(/could not deactivate/)).toBeInTheDocument();
  });

  it('switches to forbidden / sign-in when a write is rejected', async () => {
    const user = userEvent.setup();
    show(makeApi({ create: vi.fn().mockResolvedValue({ kind: 'forbidden' }) }));
    await screen.findByRole('table');
    await user.click(screen.getByRole('button', { name: 'Save location' }));
    expect(await screen.findByRole('heading', { name: 'Not permitted (403)' })).toBeInTheDocument();
  });

  it('is registered in the route registry with a nav entry', () => {
    expect(routes.some((r) => r.path === '/admin/locations' && r.nav?.label === 'Locations')).toBe(true);
    expect(zoneLabel('America/Phoenix')).toBe('Mountain (no DST)');
    expect(zoneLabel('Europe/Paris')).toBe('Europe/Paris');
  });
});

describe('defaultApi', () => {
  const stub = (status: number, body: unknown) => {
    const f = vi.fn().mockResolvedValue({ status, json: () => Promise.resolve(body) });
    vi.stubGlobal('fetch', f);
    return f;
  };
  const input = { name: 'A', timeZone: 'America/Chicago', postalCodes: ['75074'], defaultCapacity: 1 };

  it('is unauthenticated without a token and never calls the network', async () => {
    const f = stub(200, {});
    expect(await defaultApi.load()).toEqual({ kind: 'unauthenticated' });
    expect(f).not.toHaveBeenCalled();
  });

  it('loads with the staff token and maps statuses', async () => {
    sessionStorage.setItem(STAFF_SESSION_KEY, JSON.stringify({ accessToken: 'staff' }));
    const f = stub(200, { items: [dallas] });
    expect(await defaultApi.load()).toEqual({ kind: 'ok', items: [dallas] });
    expect((f.mock.calls[0][1] as { headers: Record<string, string> }).headers.Authorization).toBe('Bearer staff');
    stub(403, null);
    expect(await defaultApi.load()).toEqual({ kind: 'forbidden' });
    stub(401, null);
    expect(await defaultApi.load()).toEqual({ kind: 'unauthenticated' });
    stub(500, null);
    await expect(defaultApi.load()).rejects.toThrow();
    stub(200, {});
    await expect(defaultApi.load()).rejects.toThrow();
  });

  it('falls back to a customer token so the server answers 403', async () => {
    sessionStorage.setItem('spark.session', JSON.stringify({ accessToken: 'cust' }));
    const f = stub(403, null);
    expect(await defaultApi.load()).toEqual({ kind: 'forbidden' });
    expect((f.mock.calls[0][1] as { headers: Record<string, string> }).headers.Authorization).toBe('Bearer cust');
  });

  it('ignores malformed session storage', async () => {
    sessionStorage.setItem(STAFF_SESSION_KEY, '{not json');
    expect(await defaultApi.load()).toEqual({ kind: 'unauthenticated' });
  });

  it('create/update map 201/200/422/400/403/401 and other statuses throw', async () => {
    sessionStorage.setItem(STAFF_SESSION_KEY, JSON.stringify({ accessToken: 'staff' }));
    const f = stub(201, dallas);
    expect(await defaultApi.create(input)).toEqual({ kind: 'ok', location: dallas });
    expect(f.mock.calls[0][0]).toBe('/api/v1/admin/locations');
    expect((f.mock.calls[0][1] as { method: string }).method).toBe('POST');
    const g = stub(200, dallas);
    expect(await defaultApi.update('d1', input)).toEqual({ kind: 'ok', location: dallas });
    expect(g.mock.calls[0][0]).toBe('/api/v1/admin/locations/d1');
    stub(422, { code: 'AREA_OVERLAP', postalCode: '75074', locationName: 'Dallas' });
    expect(await defaultApi.create(input)).toEqual({ kind: 'overlap', postalCode: '75074', locationName: 'Dallas' });
    stub(400, { errors: { name: 'x' } });
    expect(await defaultApi.create(input)).toEqual({ kind: 'invalid', errors: { name: 'x' } });
    stub(403, null);
    expect(await defaultApi.create(input)).toEqual({ kind: 'forbidden' });
    stub(401, null);
    expect(await defaultApi.create(input)).toEqual({ kind: 'unauthenticated' });
    stub(500, null);
    await expect(defaultApi.create(input)).rejects.toThrow();
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ status: 403, json: () => Promise.reject(new Error('no body')) }));
    await waitFor(async () => expect(await defaultApi.create(input)).toEqual({ kind: 'forbidden' }));
  });
});
