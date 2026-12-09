import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { Profile, UnauthorizedError, loadProfile, saveProfile, type ProfileData, type SaveResult } from './Profile';

const base: ProfileData = { name: 'Jordan Rivera', email: 'jordan@example.com', phone: '(972) 555-0142' };

beforeEach(() => sessionStorage.setItem('spark.session', JSON.stringify({ accessToken: 'a', refreshToken: 'r-token' })));
afterEach(() => {
  vi.unstubAllGlobals();
  sessionStorage.clear();
});

function setup(load: () => Promise<ProfileData>, save: (p: ProfileData) => Promise<SaveResult> = () => Promise.resolve({ status: 'ok', profile: base })) {
  render(
    <MemoryRouter initialEntries={['/account/profile']}>
      <Routes>
        <Route path="/account/profile" element={<Profile load={load} save={save} />} />
        <Route path="/account/homes" element={<h1>Homes page</h1>} />
        <Route path="/signin" element={<h1>Sign in page</h1>} />
      </Routes>
    </MemoryRouter>,
  );
  return userEvent.setup();
}

describe('Profile (SCR-005)', () => {
  it('shows loading, then the saved details (default state)', async () => {
    let resolve: (p: ProfileData) => void = () => {};
    setup(() => new Promise((r) => { resolve = r; }));
    expect(screen.getByText('Loading contact details...')).toBeInTheDocument();
    resolve(base);
    expect(await screen.findByRole('heading', { name: 'Your account' })).toBeInTheDocument();
    expect(screen.getByLabelText('Full name')).toHaveValue('Jordan Rivera');
    expect(screen.getByLabelText('Email')).toHaveValue('jordan@example.com');
    expect(screen.getByLabelText('Mobile phone')).toHaveValue('(972) 555-0142');
    expect(screen.getByRole('link', { name: 'Homes' })).toHaveAttribute('href', '/account/homes');
  });

  it('saves edited details and confirms (AC-007)', async () => {
    const save = vi.fn((p: ProfileData) => Promise.resolve<SaveResult>({ status: 'ok', profile: p }));
    const user = setup(() => Promise.resolve(base), save);
    const name = await screen.findByLabelText('Full name');
    await user.clear(name);
    await user.type(name, 'Jordan R.');
    await user.clear(screen.getByLabelText('Mobile phone'));
    await user.click(screen.getByRole('button', { name: 'Save changes' }));

    expect(save).toHaveBeenCalledWith({ name: 'Jordan R.', email: 'jordan@example.com', phone: null });
    expect(await screen.findByText('Saved. Your details are updated.')).toBeInTheDocument();
    expect(screen.getByLabelText('Full name')).toHaveValue('Jordan R.');
  });

  it('shows field errors from the server and keeps the entered values', async () => {
    const user = setup(() => Promise.resolve(base), () => Promise.resolve({ status: 'invalid', fields: { email: 'Enter a valid email address, like name@example.com.' } }));
    await user.click(await screen.findByRole('button', { name: 'Save changes' }));
    const email = screen.getByLabelText('Email');
    expect(await screen.findByText(/Enter a valid email address/)).toBeInTheDocument();
    expect(email).toHaveAttribute('aria-invalid', 'true');
    expect(screen.queryByText(/Saved\./)).not.toBeInTheDocument();
  });

  it('shows the error state when saving fails and recovers with Try again', async () => {
    const load = vi.fn(() => Promise.resolve(base));
    const user = setup(load, () => Promise.reject(new Error('boom')));
    await user.click(await screen.findByRole('button', { name: 'Save changes' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('We could not save your changes.');
    await user.click(screen.getByRole('button', { name: 'Try again' }));
    expect(await screen.findByLabelText('Full name')).toBeInTheDocument();
    expect(load).toHaveBeenCalledTimes(2);
  });

  it('shows the error state when loading fails', async () => {
    setup(() => Promise.reject(new Error('down')));
    expect(await screen.findByRole('alert')).toHaveTextContent('Something went wrong.');
  });

  it('redirects to sign-in when there is no session or the API says 401', async () => {
    sessionStorage.clear();
    setup(() => Promise.resolve(base));
    expect(await screen.findByRole('heading', { name: 'Sign in page' })).toBeInTheDocument();
  });

  it('redirects to sign-in on 401 from the API', async () => {
    setup(() => Promise.reject(new UnauthorizedError()));
    expect(await screen.findByRole('heading', { name: 'Sign in page' })).toBeInTheDocument();
  });
});

describe('profile API helpers', () => {
  it('loadProfile sends the session credential and returns the profile', async () => {
    const f = vi.fn(() => Promise.resolve(new Response(JSON.stringify(base), { status: 200 })));
    vi.stubGlobal('fetch', f);
    expect(await loadProfile()).toEqual(base);
    expect(f).toHaveBeenCalledWith('/api/v1/me/profile', { headers: expect.objectContaining({ Authorization: 'Bearer r-token' }) });
  });

  it('loadProfile maps 401 to UnauthorizedError and other failures to Error', async () => {
    vi.stubGlobal('fetch', vi.fn(() => Promise.resolve(new Response('', { status: 401 }))));
    await expect(loadProfile()).rejects.toBeInstanceOf(UnauthorizedError);
    vi.stubGlobal('fetch', vi.fn(() => Promise.resolve(new Response('', { status: 500 }))));
    await expect(loadProfile()).rejects.toThrow('Could not load profile');
  });

  it('saveProfile returns field errors on 422 and the profile on 200', async () => {
    vi.stubGlobal('fetch', vi.fn(() => Promise.resolve(new Response(JSON.stringify({ fields: { name: 'x' } }), { status: 422 }))));
    expect(await saveProfile(base)).toEqual({ status: 'invalid', fields: { name: 'x' } });
    vi.stubGlobal('fetch', vi.fn(() => Promise.resolve(new Response(JSON.stringify(base), { status: 200 }))));
    expect(await saveProfile(base)).toEqual({ status: 'ok', profile: base });
  });

  it('saveProfile maps 401 and 500', async () => {
    vi.stubGlobal('fetch', vi.fn(() => Promise.resolve(new Response('', { status: 401 }))));
    await expect(saveProfile(base)).rejects.toBeInstanceOf(UnauthorizedError);
    vi.stubGlobal('fetch', vi.fn(() => Promise.resolve(new Response('', { status: 500 }))));
    await expect(saveProfile(base)).rejects.toThrow('Could not save profile');
  });

  it('does not throw on a corrupted session value', async () => {
    sessionStorage.setItem('spark.session', '{bad');
    vi.stubGlobal('fetch', vi.fn(() => Promise.resolve(new Response('', { status: 401 }))));
    await expect(waitFor(() => loadProfile())).rejects.toBeInstanceOf(UnauthorizedError);
  });
});
