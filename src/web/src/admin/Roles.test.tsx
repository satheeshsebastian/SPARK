import { render, screen, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { collectRoutes, routes } from '../routes/registry';
import { Roles, loadRoles, type PermissionRowDto, type RolesResult } from './Roles';
import { STAFF_SESSION_KEY } from './StaffSignIn';

afterEach(() => {
  vi.unstubAllGlobals();
  sessionStorage.clear();
});

const rows: PermissionRowDto[] = [
  { permission: 'Issue refunds', crewManager: false, locationAdmin: true, centralAdmin: true },
  { permission: 'Change prices, discounts, loyalty rules', crewManager: false, locationAdmin: false, centralAdmin: true },
];

const show = (loader: () => Promise<RolesResult>) =>
  render(<MemoryRouter><Roles loader={loader} /></MemoryRouter>);

describe('Roles (SCR-061)', () => {
  it('shows the loading state first', () => {
    show(() => new Promise(() => {}));
    expect(screen.getByRole('status')).toHaveAttribute('aria-busy', 'true');
  });

  it('shows the permission matrix with Allowed/Denied cells', async () => {
    show(() => Promise.resolve({ kind: 'ok', rows }));
    expect(await screen.findByRole('heading', { name: 'Roles and permissions' })).toBeInTheDocument();
    const prices = screen.getByRole('row', { name: /Change prices/ });
    expect(within(prices).getAllByLabelText('Denied')).toHaveLength(2);
    expect(within(prices).getAllByLabelText('Allowed')).toHaveLength(1);
    expect(screen.getByRole('columnheader', { name: 'Crew Manager' })).toBeInTheDocument();
    expect(screen.getByText(/Customer accounts have no staff permissions/)).toBeInTheDocument();
  });

  it('shows the forbidden state with a way back (AC-005, AC-006)', async () => {
    show(() => Promise.resolve({ kind: 'forbidden' }));
    expect(await screen.findByRole('heading', { name: 'Not permitted (403)' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Back to reports' })).toHaveAttribute('href', '/admin/reports');
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });

  it('asks unauthenticated users to sign in', async () => {
    show(() => Promise.resolve({ kind: 'unauthenticated' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Sign in to view roles');
    expect(screen.getByRole('link', { name: 'Staff sign-in' })).toHaveAttribute('href', '/staff/signin');
  });

  it('shows an error when loading fails', async () => {
    show(() => Promise.reject(new Error('x')));
    expect(await screen.findByRole('alert')).toHaveTextContent('could not load');
  });

  it('loadRoles uses the staff token, maps statuses and rejects bad bodies', async () => {
    expect(await loadRoles()).toEqual({ kind: 'unauthenticated' });
    sessionStorage.setItem(STAFF_SESSION_KEY, JSON.stringify({ accessToken: 'staff' }));
    const f = vi.fn().mockResolvedValue({ status: 200, json: () => Promise.resolve({ rows }) });
    vi.stubGlobal('fetch', f);
    expect(await loadRoles()).toEqual({ kind: 'ok', rows });
    expect((f.mock.calls[0][1] as { headers: Record<string, string> }).headers.Authorization).toBe('Bearer staff');
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ status: 403 }));
    expect(await loadRoles()).toEqual({ kind: 'forbidden' });
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ status: 401 }));
    expect(await loadRoles()).toEqual({ kind: 'unauthenticated' });
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ status: 500 }));
    await expect(loadRoles()).rejects.toThrow();
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ status: 200, json: () => Promise.resolve({}) }));
    await expect(loadRoles()).rejects.toThrow();
  });

  it('loadRoles falls back to a customer token so the server answers 403', async () => {
    sessionStorage.setItem('spark.session', JSON.stringify({ accessToken: 'cust' }));
    const f = vi.fn().mockResolvedValue({ status: 403 });
    vi.stubGlobal('fetch', f);
    expect(await loadRoles()).toEqual({ kind: 'forbidden' });
    expect((f.mock.calls[0][1] as { headers: Record<string, string> }).headers.Authorization).toBe('Bearer cust');
  });

  it('is registered in the route registry with a nav entry', () => {
    expect(routes.some((r) => r.path === '/admin/roles' && r.nav?.label === 'Roles and permissions')).toBe(true);
    expect(routes.some((r) => r.path === '/staff/signin')).toBe(true);
    expect(collectRoutes({})).toEqual([]);
  });
});
