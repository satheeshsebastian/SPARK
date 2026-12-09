import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { UnauthorizedError } from './Profile';
import { Preferences, loadPreferences, savePreferences, type PreferencesData, type PreferencesSaveResult } from './Preferences';

const base: PreferencesData = {
  roomTypes: ['Entryway', 'Porch'],
  styles: ['Classic'],
  colors: ['Red and gold'],
  specialRequests: 'Pet-safe materials please.',
};

beforeEach(() => sessionStorage.setItem('spark.session', JSON.stringify({ accessToken: 'a', refreshToken: 'r-token' })));
afterEach(() => {
  vi.unstubAllGlobals();
  sessionStorage.clear();
});

function setup(
  load: () => Promise<PreferencesData>,
  save: (p: PreferencesData) => Promise<PreferencesSaveResult> = (p) => Promise.resolve({ status: 'ok', preferences: p }),
) {
  render(
    <MemoryRouter initialEntries={['/account/preferences']}>
      <Routes>
        <Route path="/account/preferences" element={<Preferences load={load} save={save} />} />
        <Route path="/signin" element={<h1>Sign in page</h1>} />
      </Routes>
    </MemoryRouter>,
  );
  return userEvent.setup();
}

describe('Preferences (SCR-007)', () => {
  it('shows loading, then saved selections (default state)', async () => {
    let resolve: (p: PreferencesData) => void = () => {};
    setup(() => new Promise((r) => { resolve = r; }));
    expect(screen.getByText('Loading preferences...')).toBeInTheDocument();
    resolve(base);
    expect(await screen.findByRole('heading', { name: 'Decorating preferences' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Entryway' })).toHaveAttribute('aria-pressed', 'true');
    expect(screen.getByRole('button', { name: 'Kitchen' })).toHaveAttribute('aria-pressed', 'false');
    expect(screen.getByRole('button', { name: 'Classic' })).toHaveAttribute('aria-pressed', 'true');
    expect(screen.getByRole('button', { name: 'Red and gold' })).toHaveAttribute('aria-pressed', 'true');
    expect(screen.getByLabelText('Special requests')).toHaveValue('Pet-safe materials please.');
    expect(screen.getByRole('link', { name: 'Homes' })).toHaveAttribute('href', '/account/homes');
    expect(screen.getByRole('link', { name: 'Preferences' })).toHaveAttribute('aria-current', 'true');
  });

  it('saves edited selections and confirms (AC-010)', async () => {
    const save = vi.fn((p: PreferencesData) => Promise.resolve<PreferencesSaveResult>({ status: 'ok', preferences: p }));
    const user = setup(() => Promise.resolve(base), save);
    await user.click(await screen.findByRole('button', { name: 'Kitchen' }));
    await user.click(screen.getByRole('button', { name: 'Porch' }));
    await user.click(screen.getByRole('button', { name: 'Teal' }));
    const special = screen.getByLabelText('Special requests');
    await user.clear(special);
    await user.type(special, 'No ornaments on stairs');
    await user.click(screen.getByRole('button', { name: 'Save preferences' }));

    expect(save).toHaveBeenCalledWith({
      roomTypes: ['Entryway', 'Kitchen'],
      styles: ['Classic'],
      colors: ['Red and gold', 'Teal'],
      specialRequests: 'No ornaments on stairs',
    });
    expect(await screen.findByText('Preferences saved. Your home page will reflect them.')).toBeInTheDocument();
  });

  it('sends null special requests when blank', async () => {
    const save = vi.fn((p: PreferencesData) => Promise.resolve<PreferencesSaveResult>({ status: 'ok', preferences: p }));
    const user = setup(() => Promise.resolve(base), save);
    await user.clear(await screen.findByLabelText('Special requests'));
    await user.click(screen.getByRole('button', { name: 'Save preferences' }));
    await waitFor(() => expect(save).toHaveBeenCalled());
    expect(save.mock.calls[0][0].specialRequests).toBeNull();
  });

  it('shows server field errors without the success message', async () => {
    const user = setup(
      () => Promise.resolve(base),
      () => Promise.resolve({ status: 'invalid', fields: { specialRequests: 'Use 500 characters or fewer.' } }),
    );
    await user.click(await screen.findByRole('button', { name: 'Save preferences' }));
    expect(await screen.findByText('Use 500 characters or fewer.')).toBeInTheDocument();
    expect(screen.queryByText(/Preferences saved/)).not.toBeInTheDocument();
  });

  it('shows the error state and retries', async () => {
    const load = vi.fn<() => Promise<PreferencesData>>().mockRejectedValueOnce(new Error('boom')).mockResolvedValueOnce(base);
    const user = setup(load);
    expect(await screen.findByRole('alert')).toHaveTextContent('Preferences were not saved.');
    await user.click(screen.getByRole('button', { name: 'Try again' }));
    expect(await screen.findByRole('heading', { name: 'Decorating preferences' })).toBeInTheDocument();
    expect(load).toHaveBeenCalledTimes(2);
  });

  it('shows the error state when saving fails', async () => {
    const user = setup(() => Promise.resolve(base), () => Promise.reject(new Error('boom')));
    await user.click(await screen.findByRole('button', { name: 'Save preferences' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Something went wrong.');
  });

  it('redirects to sign in when the session is rejected', async () => {
    setup(() => Promise.reject(new UnauthorizedError()));
    expect(await screen.findByRole('heading', { name: 'Sign in page' })).toBeInTheDocument();
  });

  it('redirects to sign in when there is no session', () => {
    sessionStorage.clear();
    setup(() => Promise.resolve(base));
    expect(screen.getByRole('heading', { name: 'Sign in page' })).toBeInTheDocument();
  });
});

describe('preferences API client', () => {
  it('loads with the session credential and throws Unauthorized on 401', async () => {
    const fetchMock = vi.fn().mockResolvedValueOnce({ ok: true, status: 200, json: () => Promise.resolve(base) })
      .mockResolvedValueOnce({ ok: false, status: 401 });
    vi.stubGlobal('fetch', fetchMock);
    expect(await loadPreferences()).toEqual(base);
    expect(fetchMock.mock.calls[0][0]).toBe('/api/v1/me/preferences');
    expect(fetchMock.mock.calls[0][1].headers.Authorization).toBe('Bearer r-token');
    await expect(loadPreferences()).rejects.toBeInstanceOf(UnauthorizedError);
  });

  it('saves with PUT and maps 422 to field errors', async () => {
    const fetchMock = vi.fn().mockResolvedValueOnce({ ok: true, status: 200, json: () => Promise.resolve(base) })
      .mockResolvedValueOnce({ ok: false, status: 422, json: () => Promise.resolve({ fields: { roomTypes: 'bad' } }) });
    vi.stubGlobal('fetch', fetchMock);
    expect(await savePreferences(base)).toEqual({ status: 'ok', preferences: base });
    expect(fetchMock.mock.calls[0][1].method).toBe('PUT');
    expect(await savePreferences(base)).toEqual({ status: 'invalid', fields: { roomTypes: 'bad' } });
  });
});
