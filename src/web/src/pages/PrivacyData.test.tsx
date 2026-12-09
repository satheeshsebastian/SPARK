import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { UnauthorizedError } from './Profile';
import { PrivacyData, requestDelete, requestExport, type DeleteResult } from './PrivacyData';

beforeEach(() => sessionStorage.setItem('spark.session', JSON.stringify({ accessToken: 'a', refreshToken: 'r-token' })));
afterEach(() => {
  vi.unstubAllGlobals();
  sessionStorage.clear();
});

function setup(
  load: () => Promise<void> = () => Promise.resolve(),
  exportData: () => Promise<void> = () => Promise.resolve(),
  deleteAccount: () => Promise<DeleteResult> = () => Promise.resolve({ status: 'ok' }),
) {
  render(
    <MemoryRouter initialEntries={['/account/privacy']}>
      <Routes>
        <Route path="/account/privacy" element={<PrivacyData load={load} exportData={exportData} deleteAccount={deleteAccount} />} />
        <Route path="/signin" element={<h1>Sign in page</h1>} />
      </Routes>
    </MemoryRouter>,
  );
  return userEvent.setup();
}

describe('PrivacyData (SCR-035)', () => {
  it('shows loading, then the protections and choices (default state)', async () => {
    let resolve: () => void = () => {};
    setup(() => new Promise<void>((r) => { resolve = r; }));
    expect(screen.getByText('Loading privacy settings...')).toBeInTheDocument();
    resolve();
    expect(await screen.findByRole('heading', { name: 'Privacy and your data' })).toBeInTheDocument();
    expect(screen.getByText(/encrypted in transit and at rest/)).toBeInTheDocument();
    expect(screen.getByText(/out of application logs/)).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Privacy and data' })).toHaveAttribute('aria-current', 'true');
  });

  it('redirects to sign in without a session or on 401', async () => {
    sessionStorage.clear();
    setup();
    expect(await screen.findByRole('heading', { name: 'Sign in page' })).toBeInTheDocument();
  });

  it('redirects to sign in when the session is rejected', async () => {
    setup(() => Promise.reject(new UnauthorizedError()));
    expect(await screen.findByRole('heading', { name: 'Sign in page' })).toBeInTheDocument();
  });

  it('shows the error state and retries', async () => {
    const load = vi.fn().mockRejectedValueOnce(new Error('boom')).mockResolvedValue(undefined);
    const user = setup(load);
    expect(await screen.findByRole('alert')).toHaveTextContent('Something went wrong.');
    await user.click(screen.getByRole('button', { name: 'Try again' }));
    expect(await screen.findByRole('heading', { name: 'Privacy and your data' })).toBeInTheDocument();
    expect(load).toHaveBeenCalledTimes(2);
  });

  it('requests an export and confirms it', async () => {
    const exportData = vi.fn().mockResolvedValue(undefined);
    const user = setup(undefined, exportData);
    await user.click(await screen.findByRole('button', { name: 'Request my data export' }));
    expect(await screen.findByText('Export requested. We will email a download link within 7 days.')).toBeInTheDocument();
    expect(exportData).toHaveBeenCalledTimes(1);
  });

  it('shows the error state when the export fails', async () => {
    const user = setup(undefined, () => Promise.reject(new Error('x')));
    await user.click(await screen.findByRole('button', { name: 'Request my data export' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Your request could not be submitted.');
  });

  it('requires the confirmation checkbox before deleting, then deletes and ends the session', async () => {
    const del = vi.fn().mockResolvedValue({ status: 'ok' });
    const user = setup(undefined, undefined, del);
    await user.click(await screen.findByRole('button', { name: 'Delete my account' }));
    expect(screen.getByText(/This cannot be undone/)).toBeInTheDocument();
    const confirm = screen.getByRole('button', { name: 'Confirm deletion' });
    expect(confirm).toBeDisabled();
    await user.click(screen.getByLabelText('I understand and want to delete my account.'));
    expect(confirm).toBeEnabled();
    await user.click(confirm);
    expect(await screen.findByText(/Your account has been deleted/)).toBeInTheDocument();
    expect(del).toHaveBeenCalledTimes(1);
    expect(sessionStorage.getItem('spark.session')).toBeNull();
  });

  it('shows the server message when deletion is blocked and keeps the session', async () => {
    const user = setup(undefined, undefined, () => Promise.resolve({ status: 'blocked', message: 'Open orders must be completed first.' }));
    await user.click(await screen.findByRole('button', { name: 'Delete my account' }));
    await user.click(screen.getByLabelText('I understand and want to delete my account.'));
    await user.click(screen.getByRole('button', { name: 'Confirm deletion' }));
    expect(await screen.findByText('Open orders must be completed first.')).toBeInTheDocument();
    expect(sessionStorage.getItem('spark.session')).not.toBeNull();
  });
});

describe('privacy API helpers', () => {
  it('requestExport posts with the bearer credential', async () => {
    const fetchMock = vi.fn().mockResolvedValue({ ok: true, status: 202 });
    vi.stubGlobal('fetch', fetchMock);
    await requestExport();
    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit];
    expect(url).toBe('/api/v1/me/privacy/export');
    expect(init.method).toBe('POST');
    expect((init.headers as Record<string, string>).Authorization).toBe('Bearer r-token');
  });

  it('requestExport throws UnauthorizedError on 401', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ ok: false, status: 401 }));
    await expect(requestExport()).rejects.toBeInstanceOf(UnauthorizedError);
  });

  it('requestDelete sends confirm and maps 202, 409 and failures', async () => {
    const fetchMock = vi.fn()
      .mockResolvedValueOnce({ ok: true, status: 202 })
      .mockResolvedValueOnce({ ok: false, status: 409, json: () => Promise.resolve({ message: 'Open orders.' }) })
      .mockResolvedValueOnce({ ok: false, status: 500 });
    vi.stubGlobal('fetch', fetchMock);
    expect(await requestDelete()).toEqual({ status: 'ok' });
    expect(JSON.parse((fetchMock.mock.calls[0] as [string, RequestInit])[1].body as string)).toEqual({ confirm: true });
    expect(await requestDelete()).toEqual({ status: 'blocked', message: 'Open orders.' });
    await expect(requestDelete()).rejects.toThrow();
    await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(3));
  });
});
