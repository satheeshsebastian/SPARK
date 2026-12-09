import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import {
  STAFF_HOME_PATH,
  STAFF_SESSION_KEY,
  StaffSignIn,
  probeCustomerSession,
  staffSignInRequest,
  type StaffSignInResult,
} from './StaffSignIn';

afterEach(() => {
  vi.unstubAllGlobals();
  sessionStorage.clear();
});

const none = () => Promise.resolve('none' as const);

function setup(submit: (e: string, p: string) => Promise<StaffSignInResult>, probe: () => Promise<'forbidden' | 'none'> = none) {
  render(
    <MemoryRouter initialEntries={['/staff/signin']}>
      <Routes>
        <Route path="/staff/signin" element={<StaffSignIn submit={submit} probe={probe} />} />
        <Route path="/signin" element={<h1>Customer sign-in page</h1>} />
        <Route path={STAFF_HOME_PATH} element={<h1>Reports</h1>} />
      </Routes>
    </MemoryRouter>,
  );
  return userEvent.setup();
}

async function fill(user: ReturnType<typeof userEvent.setup>) {
  await user.type(screen.getByLabelText(/^Work email/), 'alex@spark.example');
  await user.type(screen.getByLabelText(/^Password/), 'Correct-Horse-9');
  await user.click(screen.getByRole('button', { name: 'Sign in' }));
}

describe('StaffSignIn (SCR-037)', () => {
  it('shows the default state with the customer-account note', () => {
    setup(() => Promise.resolve({ status: 'invalid' }));
    expect(screen.getByRole('heading', { name: 'SPARK staff sign-in' })).toBeInTheDocument();
    expect(screen.getByText(/Customer accounts cannot sign in here/)).toBeInTheDocument();
    expect(screen.getByLabelText(/^Work email/)).toBeRequired();
  });

  it('signs in, stores the staff session and lands on reports', async () => {
    const user = setup(() => Promise.resolve({ status: 'ok', accessToken: 'tok', roles: ['CENTRAL_ADMIN'], locationIds: [] }));
    await fill(user);
    expect(await screen.findByRole('heading', { name: 'Reports' })).toBeInTheDocument();
    expect(JSON.parse(sessionStorage.getItem(STAFF_SESSION_KEY)!)).toMatchObject({ accessToken: 'tok', roles: ['CENTRAL_ADMIN'] });
  });

  it('shows the loading state while signing in', async () => {
    const user = setup(() => new Promise(() => {}));
    await fill(user);
    expect(screen.getByRole('status')).toHaveAttribute('aria-busy', 'true');
  });

  it('shows the error state on invalid credentials and clears the password', async () => {
    const user = setup(() => Promise.resolve({ status: 'invalid' }));
    await fill(user);
    expect(await screen.findByRole('alert')).toHaveTextContent('Sign-in failed. Check your email and password.');
    expect(screen.getByLabelText(/^Password/)).toHaveValue('');
    expect(sessionStorage.getItem(STAFF_SESSION_KEY)).toBeNull();
  });

  it('shows the error state when the request fails', async () => {
    const user = setup(() => Promise.reject(new Error('network')));
    await fill(user);
    expect(await screen.findByRole('alert')).toHaveTextContent('Sign-in failed');
  });

  it('shows the forbidden state with a customer sign-in link when the API answers 403 (AC-005)', async () => {
    const user = setup(() => Promise.resolve({ status: 'forbidden' }));
    await fill(user);
    expect(await screen.findByRole('alert')).toHaveTextContent('cannot open staff pages (403)');
    await user.click(screen.getByRole('link', { name: 'Customer sign-in' }));
    expect(await screen.findByRole('heading', { name: 'Customer sign-in page' })).toBeInTheDocument();
  });

  it('shows the forbidden state when an open customer session is refused by the staff API', async () => {
    setup(() => Promise.resolve({ status: 'invalid' }), () => Promise.resolve('forbidden'));
    expect(await screen.findByRole('alert')).toHaveTextContent('customer account');
  });

  it('staffSignInRequest maps 200, 401, 403 and other statuses', async () => {
    const reply = (status: number, body?: unknown) => vi.fn().mockResolvedValue({ status, json: () => Promise.resolve(body) });
    vi.stubGlobal('fetch', reply(200, { accessToken: 'a', roles: ['LOCATION_ADMIN'], locationIds: ['l1'] }));
    expect(await staffSignInRequest(' a@b.co ', 'pw')).toEqual({ status: 'ok', accessToken: 'a', roles: ['LOCATION_ADMIN'], locationIds: ['l1'] });
    vi.stubGlobal('fetch', reply(401));
    expect(await staffSignInRequest('a@b.co', 'pw')).toEqual({ status: 'invalid' });
    vi.stubGlobal('fetch', reply(403));
    expect(await staffSignInRequest('a@b.co', 'pw')).toEqual({ status: 'forbidden' });
    vi.stubGlobal('fetch', reply(500));
    await expect(staffSignInRequest('a@b.co', 'pw')).rejects.toThrow();
  });

  it('probeCustomerSession reports forbidden only for a customer token refused with 403', async () => {
    expect(await probeCustomerSession()).toBe('none');
    sessionStorage.setItem('spark.session', JSON.stringify({ accessToken: 'cust' }));
    const fetchMock = vi.fn().mockResolvedValue({ status: 403 });
    vi.stubGlobal('fetch', fetchMock);
    expect(await probeCustomerSession()).toBe('forbidden');
    expect(fetchMock).toHaveBeenCalledWith('/api/v1/staff/me', { headers: { Authorization: 'Bearer cust' } });
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ status: 200 }));
    expect(await probeCustomerSession()).toBe('none');
    vi.stubGlobal('fetch', vi.fn().mockRejectedValue(new Error('down')));
    expect(await probeCustomerSession()).toBe('none');
    sessionStorage.setItem('spark.session', 'not json');
    expect(await probeCustomerSession()).toBe('none');
    await waitFor(() => undefined);
  });
});
