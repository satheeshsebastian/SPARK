import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { HOME_PATH, SESSION_KEY, SignIn, signInRequest, type SignInResult } from './SignIn';

afterEach(() => {
  vi.unstubAllGlobals();
  sessionStorage.clear();
});

function setup(submit: (e: string, p: string) => Promise<SignInResult>) {
  render(
    <MemoryRouter initialEntries={['/signin']}>
      <Routes>
        <Route path="/signin" element={<SignIn submit={submit} />} />
        <Route path={HOME_PATH} element={<h1>Personalized home</h1>} />
      </Routes>
    </MemoryRouter>,
  );
  return userEvent.setup();
}

async function submitForm(user: ReturnType<typeof userEvent.setup>) {
  await user.type(screen.getByLabelText(/^Email/), 'jordan@example.com');
  await user.type(screen.getByLabelText(/^Password/), 'Correct-Horse-9');
  await user.click(screen.getByRole('button', { name: 'Sign in' }));
}

describe('SignIn (SCR-003)', () => {
  it('shows the default state with links', () => {
    setup(() => Promise.resolve({ status: 'invalid' }));
    expect(screen.getByRole('heading', { name: 'Welcome back' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Create an account' })).toHaveAttribute('href', '/register');
  });

  it('shows loading then lands on the home page and stores the session (AC-003)', async () => {
    let resolve: (r: SignInResult) => void = () => {};
    const user = setup(() => new Promise((r) => { resolve = r; }));
    await submitForm(user);
    const status = screen.getByRole('status');
    expect(status).toHaveAttribute('aria-busy', 'true');
    expect(status).toHaveTextContent('Loading your account...');
    resolve({ status: 'ok', accessToken: 'a', refreshToken: 'r' });
    expect(await screen.findByRole('heading', { name: 'Personalized home' })).toBeInTheDocument();
    expect(JSON.parse(sessionStorage.getItem(SESSION_KEY)!)).toEqual({ accessToken: 'a', refreshToken: 'r' });
  });

  it('shows the generic error state for bad credentials and clears the password', async () => {
    const user = setup(() => Promise.resolve({ status: 'invalid' }));
    await submitForm(user);
    expect(await screen.findByRole('alert')).toHaveTextContent('Email or password is incorrect.');
    expect(screen.getByLabelText(/^Password/)).toHaveAttribute('aria-invalid', 'true');
    expect(screen.getByLabelText(/^Password/)).toHaveValue('');
    expect(screen.getByText('Check your password and try again.')).toBeInTheDocument();
    expect(sessionStorage.getItem(SESSION_KEY)).toBeNull();
  });

  it('shows the locked state with a disabled button and no hint about the email (AC-004)', async () => {
    const user = setup(() => Promise.resolve({ status: 'throttled' }));
    await submitForm(user);
    expect(await screen.findByRole('status')).toHaveTextContent('Too many attempts. Please wait 15 minutes or reset your password.');
    expect(screen.getByRole('button', { name: 'Sign in' })).toBeDisabled();
    expect(screen.queryByText(/exist|not found|no account/i)).not.toBeInTheDocument();
  });

  it('shows a retry message when the request fails', async () => {
    const user = setup(() => Promise.reject(new Error('net')));
    await submitForm(user);
    expect(await screen.findByRole('alert')).toHaveTextContent('could not sign you in');
  });
});

describe('signInRequest', () => {
  it('maps 200, 401, 429 and throws otherwise', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ status: 200, json: () => Promise.resolve({ accessToken: 'a', refreshToken: 'r' }) }));
    await expect(signInRequest(' a@b.co ', 'x')).resolves.toEqual({ status: 'ok', accessToken: 'a', refreshToken: 'r' });
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ status: 401 }));
    await expect(signInRequest('a@b.co', 'x')).resolves.toEqual({ status: 'invalid' });
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ status: 429 }));
    await expect(signInRequest('a@b.co', 'x')).resolves.toEqual({ status: 'throttled' });
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ status: 500 }));
    await expect(signInRequest('a@b.co', 'x')).rejects.toThrow();
  });
});
