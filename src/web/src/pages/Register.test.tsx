import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { Register, registerRequest, validateRegister, type RegisterResult } from './Register';

afterEach(() => vi.unstubAllGlobals());

function setup(submit: (p: { name: string; email: string; password: string }) => Promise<RegisterResult>) {
  render(
    <MemoryRouter>
      <Register submit={submit} />
    </MemoryRouter>,
  );
  return userEvent.setup();
}

async function fill(user: ReturnType<typeof userEvent.setup>, name: string, email: string, pw: string) {
  if (name) await user.type(screen.getByLabelText(/Full name/), name);
  if (email) await user.type(screen.getByLabelText(/^Email/), email);
  if (pw) await user.type(screen.getByLabelText(/^Password/), pw);
}

describe('Register (SCR-002)', () => {
  it('shows the default state with the password hint', () => {
    setup(() => Promise.resolve({ ok: true }));
    expect(screen.getByRole('heading', { name: 'Create your account' })).toBeInTheDocument();
    expect(screen.getByText('At least 12 characters, with a number and a symbol.')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Sign in' })).toHaveAttribute('href', '/signin');
  });

  it('shows the error state for invalid fields and does not submit (AC-002)', async () => {
    const submit = vi.fn();
    const user = setup(submit);
    await fill(user, 'Jordan Rivera', 'jordan@', '');
    await user.click(screen.getByRole('button', { name: 'Create account' }));
    expect(screen.getByRole('alert')).toHaveTextContent('Please fix the 2 fields below.');
    expect(screen.getByLabelText(/^Email/)).toHaveAttribute('aria-invalid', 'true');
    expect(screen.getByText('Enter a valid email address, like name@example.com.')).toBeInTheDocument();
    expect(screen.getByText('Password must be at least 12 characters and include a number and a symbol.')).toBeInTheDocument();
    expect(submit).not.toHaveBeenCalled();
  });

  it('shows the success state after a valid submission (AC-002)', async () => {
    const submit = vi.fn().mockResolvedValue({ ok: true });
    const user = setup(submit);
    await fill(user, 'Jordan Rivera', 'jordan@example.com', 'Correct-Horse-9');
    await user.click(screen.getByRole('button', { name: 'Create account' }));
    expect(await screen.findByRole('heading', { name: 'Check your email' })).toBeInTheDocument();
    expect(screen.getByRole('status')).toHaveTextContent('We sent a verification link to jordan@example.com. It expires in 24 hours.');
    expect(screen.getByRole('link', { name: 'Continue to sign in' })).toHaveAttribute('href', '/signin');
    expect(submit).toHaveBeenCalledWith({ name: 'Jordan Rivera', email: 'jordan@example.com', password: 'Correct-Horse-9' });
  });

  it('shows server-side field errors', async () => {
    const user = setup(() => Promise.resolve({ ok: false, fields: { password: 'Password must be at least 12 characters and include a number and a symbol.' } }));
    await fill(user, 'Jordan', 'jordan@example.com', 'Correct-Horse-9');
    await user.click(screen.getByRole('button', { name: 'Create account' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Please fix the 1 field below.');
  });

  it('shows a retry message when the request fails', async () => {
    const user = setup(() => Promise.reject(new Error('net')));
    await fill(user, 'Jordan', 'jordan@example.com', 'Correct-Horse-9');
    await user.click(screen.getByRole('button', { name: 'Create account' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('could not create your account');
  });

  it('toggles the terms checkbox', async () => {
    const user = setup(() => Promise.resolve({ ok: true }));
    await user.click(screen.getByLabelText(/I accept the/));
    expect(screen.getByLabelText(/I accept the/)).toBeChecked();
  });
});

describe('validateRegister', () => {
  it('accepts a compliant payload and rejects each weakness', () => {
    expect(validateRegister({ name: 'J', email: 'a@b.co', password: 'Correct-Horse-9' })).toEqual({});
    expect(validateRegister({ name: ' ', email: 'a@b.co', password: 'Correct-Horse-9' })).toHaveProperty('name');
    expect(validateRegister({ name: 'J', email: 'a@b.co', password: 'short1!' })).toHaveProperty('password');
    expect(validateRegister({ name: 'J', email: 'a@b.co', password: 'nonumberhere!!!' })).toHaveProperty('password');
    expect(validateRegister({ name: 'J', email: 'a@b.co', password: 'nosymbol123456' })).toHaveProperty('password');
  });
});

describe('registerRequest', () => {
  const p = { name: 'J', email: 'a@b.co', password: 'Correct-Horse-9' };
  it('maps 202 to ok and posts JSON', async () => {
    const f = vi.fn().mockResolvedValue({ status: 202 });
    vi.stubGlobal('fetch', f);
    await expect(registerRequest(p)).resolves.toEqual({ ok: true });
    expect(f).toHaveBeenCalledWith('/api/v1/auth/register', expect.objectContaining({ method: 'POST' }));
  });
  it('maps 422 to field errors, with a password fallback', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ status: 422, json: () => Promise.resolve({ fields: { email: 'bad' } }) }));
    await expect(registerRequest(p)).resolves.toEqual({ ok: false, fields: { email: 'bad' } });
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ status: 422, json: () => Promise.resolve({}) }));
    await expect(registerRequest(p)).resolves.toMatchObject({ ok: false });
  });
  it('throws on other statuses', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ status: 500 }));
    await expect(registerRequest(p)).rejects.toThrow();
  });
});
