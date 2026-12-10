import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { StaffMgmt, defaultApi, type StaffAccountDto, type StaffMgmtApi } from './StaffMgmt';

afterEach(() => {
  vi.unstubAllGlobals();
  sessionStorage.clear();
});

const dfw = { id: 'l1', name: 'Dallas-Fort Worth' };

const acct = (over: Partial<StaffAccountDto> = {}): StaffAccountDto => ({
  id: 's1', name: 'Sam Patel', email: 'sam@spark.example', role: 'LOCATION_CREW_MANAGER', roleLabel: 'Location Crew Manager', active: true, locations: [dfw], canDeactivate: true, ...over,
});

const makeApi = (items: StaffAccountDto[] = [acct()], over: Partial<StaffMgmtApi> = {}, scope = [dfw]): StaffMgmtApi => ({
  list: vi.fn().mockResolvedValue({ kind: 'ok', value: { scope, items } }),
  create: vi.fn().mockResolvedValue({ kind: 'ok', value: { account: acct({ id: 's9', name: 'Riley Gomez' }), temporaryPassword: 'Tmp-Pass-1', audited: true } }),
  deactivate: vi.fn().mockResolvedValue({ kind: 'ok', value: { account: acct({ active: false }), audited: true } }),
  ...over,
});

const show = (api: StaffMgmtApi) => render(<MemoryRouter><StaffMgmt api={api} /></MemoryRouter>);

describe('StaffMgmt (SCR-049)', () => {
  it('shows the loading state first', () => {
    show(makeApi([], { list: () => new Promise(() => {}) }));
    expect(screen.getByText('Loading staff...')).toBeInTheDocument();
  });

  it('lists the location staff with scope, role and status', async () => {
    sessionStorage.setItem('spark.staff.session', JSON.stringify({ accessToken: 't', roles: ['LOCATION_ADMIN'] }));
    show(makeApi([acct({ id: 'a', name: 'Maria Lopez', roleLabel: 'Location Admin', canDeactivate: false }), acct()]));
    expect(await screen.findByRole('heading', { name: 'Location staff' })).toBeInTheDocument();
    expect(screen.getByText('Dallas-Fort Worth')).toBeInTheDocument();
    expect(screen.getByText(/signed in as Location Admin/)).toBeInTheDocument();
    expect(screen.getByText('Location-scoped')).toBeInTheDocument();
    const rows = within(screen.getByRole('table')).getAllByRole('row');
    expect(within(rows[1]).getByText('Location Admin')).toBeInTheDocument();
    expect(within(rows[1]).queryByRole('button')).toBeNull();
    expect(within(rows[2]).getByRole('button', { name: /Deactivate/ })).toBeInTheDocument();
  });

  it('adds a crew manager, shows the audited notice with the one-time password and reloads', async () => {
    const api = makeApi();
    show(api);
    await userEvent.type(await screen.findByLabelText('Name'), 'Riley Gomez');
    await userEvent.type(screen.getByLabelText('Work email'), 'riley@spark.example');
    await userEvent.click(screen.getByRole('button', { name: 'Add' }));
    expect(api.create).toHaveBeenCalledWith({ name: 'Riley Gomez', email: 'riley@spark.example', role: 'LOCATION_CREW_MANAGER', locationId: 'l1' });
    expect(await screen.findByText(/Riley Gomez added and audited\./)).toBeInTheDocument();
    expect(screen.getByText('Tmp-Pass-1')).toBeInTheDocument();
    expect(api.list).toHaveBeenCalledTimes(2);
  });

  it('asks Central Admin to choose a location when more than one is in scope', async () => {
    const api = makeApi([], {}, [dfw, { id: 'l2', name: 'Austin' }]);
    show(api);
    await userEvent.type(await screen.findByLabelText('Name'), 'Riley');
    await userEvent.type(screen.getByLabelText('Work email'), 'r@spark.example');
    await userEvent.click(screen.getByRole('button', { name: 'Add' }));
    expect(await screen.findByText('Choose a location.')).toBeInTheDocument();
    expect(api.create).not.toHaveBeenCalled();
    await userEvent.selectOptions(screen.getByLabelText('Location'), 'l2');
    await userEvent.click(screen.getByRole('button', { name: 'Add' }));
    expect(api.create).toHaveBeenCalledWith(expect.objectContaining({ locationId: 'l2' }));
  });

  it('validates required fields before calling the API', async () => {
    const api = makeApi();
    show(api);
    await userEvent.click(await screen.findByRole('button', { name: 'Add' }));
    expect(await screen.findByText('Enter a name.')).toBeInTheDocument();
    expect(screen.getByText('Enter a work email.')).toBeInTheDocument();
    expect(api.create).not.toHaveBeenCalled();
  });

  it('shows server field errors', async () => {
    show(makeApi([acct()], { create: vi.fn().mockResolvedValue({ kind: 'invalid', errors: { email: 'That email already has a staff account.' } }) }));
    await userEvent.type(await screen.findByLabelText('Name'), 'Riley');
    await userEvent.type(screen.getByLabelText('Work email'), 'sam@spark.example');
    await userEvent.click(screen.getByRole('button', { name: 'Add' }));
    expect(await screen.findByText('That email already has a staff account.')).toBeInTheDocument();
  });

  it('shows the error state when the server answers 403', async () => {
    show(makeApi([acct()], { create: vi.fn().mockResolvedValue({ kind: 'forbidden' }) }));
    await userEvent.type(await screen.findByLabelText('Name'), 'Eve');
    await userEvent.type(screen.getByLabelText('Work email'), 'eve@spark.example');
    await userEvent.click(screen.getByRole('button', { name: 'Add' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('A Location Admin cannot create a Central Admin or staff for another location (403).');
  });

  it('deactivates a crew manager and reloads; a refusal shows the error', async () => {
    const api = makeApi();
    show(api);
    await userEvent.click(await screen.findByRole('button', { name: /Deactivate/ }));
    expect(api.deactivate).toHaveBeenCalledWith('s1');
    expect(await screen.findByText('Sam Patel deactivated and audited.')).toBeInTheDocument();
    expect(api.list).toHaveBeenCalledTimes(2);
  });

  it('shows an error when deactivation is refused or fails', async () => {
    const { unmount } = show(makeApi([acct()], { deactivate: vi.fn().mockResolvedValue({ kind: 'forbidden' }) }));
    await userEvent.click(await screen.findByRole('button', { name: /Deactivate/ }));
    expect(await screen.findByRole('alert')).toHaveTextContent('(403)');
    unmount();
    show(makeApi([acct()], { deactivate: vi.fn().mockRejectedValue(new Error('x')) }));
    await userEvent.click(await screen.findByRole('button', { name: /Deactivate/ }));
    expect(await screen.findByRole('alert')).toHaveTextContent('We could not complete that');
  });

  it('shows an empty table hint, forbidden and load-error states', async () => {
    const { unmount } = show(makeApi([]));
    expect(await screen.findByText('No staff yet. Add a crew manager below.')).toBeInTheDocument();
    unmount();
    const forbidden = show(makeApi([], { list: vi.fn().mockResolvedValue({ kind: 'forbidden' }) }));
    expect(await screen.findByText('Not permitted (403)')).toBeInTheDocument();
    forbidden.unmount();
    show(makeApi([], { list: vi.fn().mockRejectedValue(new Error('x')) }));
    expect(await screen.findByRole('alert')).toBeInTheDocument();
  });

  it('defaultApi calls the staff accounts endpoints with the staff token', async () => {
    sessionStorage.setItem('spark.staff.session', JSON.stringify({ accessToken: 'tok' }));
    const fetchMock = vi.fn().mockResolvedValue({ status: 200, json: async () => ({}) });
    vi.stubGlobal('fetch', fetchMock);
    await defaultApi.list();
    await defaultApi.create({ name: 'R', email: 'r@x.com', role: 'LOCATION_CREW_MANAGER' });
    await defaultApi.deactivate('s 1');
    expect(fetchMock.mock.calls.map((c) => [c[0], (c[1] as RequestInit).method])).toEqual([
      ['/api/v1/staff/accounts', 'GET'],
      ['/api/v1/staff/accounts', 'POST'],
      ['/api/v1/staff/accounts/s%201/deactivate', 'POST'],
    ]);
    expect((fetchMock.mock.calls[0][1] as RequestInit).headers).toMatchObject({ Authorization: 'Bearer tok' });
    expect(JSON.parse((fetchMock.mock.calls[1][1] as RequestInit).body as string)).toEqual({ name: 'R', email: 'r@x.com', role: 'LOCATION_CREW_MANAGER' });
  });
});
