import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { routes } from '../routes/registry';
import { Seasons, defaultApi, type SeasonDto, type SeasonsApi } from './Seasons';
import { STAFF_SESSION_KEY } from './StaffSignIn';

afterEach(() => {
  vi.unstubAllGlobals();
  sessionStorage.clear();
});

const summer: SeasonDto = {
  id: 's1', collection: 'Summer', year: 2027, bookingOpens: '2027-03-01', bookingCloses: '2027-06-01', serviceStart: '2027-06-01', serviceEnd: '2027-08-31',
};
const xmas: SeasonDto = {
  id: 's2', collection: 'Christmas', year: 2026, bookingOpens: '2026-09-01', bookingCloses: '2026-12-12', serviceStart: '2026-11-20', serviceEnd: '2026-12-24',
};

const makeApi = (over: Partial<SeasonsApi> = {}): SeasonsApi => ({
  load: vi.fn().mockResolvedValue({ kind: 'ok', seasons: [summer, xmas] }),
  update: vi.fn().mockResolvedValue({ kind: 'ok', season: summer }),
  ...over,
});

const show = (api: SeasonsApi) => render(<MemoryRouter><Seasons api={api} /></MemoryRouter>);

describe('Seasons (SCR-050)', () => {
  it('shows the loading state first', () => {
    show(makeApi({ load: () => new Promise(() => {}) }));
    expect(screen.getByRole('status')).toHaveAttribute('aria-busy', 'true');
  });

  it('shows the default state with formatted windows and the edit form', async () => {
    show(makeApi());
    expect(await screen.findByRole('heading', { name: 'Seasons and booking windows' })).toBeInTheDocument();
    expect(screen.getByRole('row', { name: /Summer 2027 Mar 1, 2027 Jun 1, 2027 Jun 1 - Aug 31/ })).toBeInTheDocument();
    expect(screen.getByRole('row', { name: /Christmas 2026 Sep 1, 2026 Dec 12, 2026 Nov 20 - Dec 24/ })).toBeInTheDocument();
    expect(screen.getByLabelText('Booking opens')).toHaveValue('2027-03-01');
    expect(screen.getByLabelText('Booking closes')).toHaveValue('2027-06-01');
  });

  it('shows the empty state', async () => {
    show(makeApi({ load: vi.fn().mockResolvedValue({ kind: 'ok', seasons: [] }) }));
    expect(await screen.findByText('No seasons yet')).toBeInTheDocument();
  });

  it('shows the error state when loading fails', async () => {
    show(makeApi({ load: vi.fn().mockRejectedValue(new Error('x')) }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Could not load seasons.');
  });

  it('shows forbidden and sign-in states', async () => {
    const { unmount } = show(makeApi({ load: vi.fn().mockResolvedValue({ kind: 'forbidden' }) }));
    expect(await screen.findByText('Not permitted (403)')).toBeInTheDocument();
    unmount();
    show(makeApi({ load: vi.fn().mockResolvedValue({ kind: 'unauthenticated' }) }));
    expect(await screen.findByRole('link', { name: 'Staff sign-in' })).toBeInTheDocument();
  });

  it('loads the chosen season dates into the form', async () => {
    show(makeApi());
    await screen.findByLabelText('Season');
    await userEvent.selectOptions(screen.getByLabelText('Season'), 's2');
    expect(screen.getByLabelText('Booking opens')).toHaveValue('2026-09-01');
  });

  it('saves a window and confirms with the storefront message', async () => {
    const saved = { ...summer, bookingOpens: '2027-04-01' };
    const api = makeApi({ update: vi.fn().mockResolvedValue({ kind: 'ok', season: saved }) });
    show(api);
    await screen.findByLabelText('Booking opens');
    fireEvent.change(screen.getByLabelText('Booking opens'), { target: { value: '2027-04-01' } });
    await userEvent.click(screen.getByRole('button', { name: 'Save window' }));
    expect(await screen.findByText('Saved. The storefront now shows Summer 2027 as selectable from Apr 1.')).toBeInTheDocument();
    expect(api.update).toHaveBeenCalledWith(summer, '2027-04-01', '2027-06-01');
    expect(screen.getByRole('row', { name: /Summer 2027 Apr 1, 2027/ })).toBeInTheDocument();
  });

  it('blocks closes-not-after-opens client side with the prototype error', async () => {
    const api = makeApi();
    show(api);
    await screen.findByLabelText('Booking closes');
    fireEvent.change(screen.getByLabelText('Booking closes'), { target: { value: '2027-02-01' } });
    await userEvent.click(screen.getByRole('button', { name: 'Save window' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Booking closes must be after it opens.');
    expect(api.update).not.toHaveBeenCalled();
  });

  it('requires both dates', async () => {
    const api = makeApi();
    show(api);
    await screen.findByLabelText('Booking closes');
    fireEvent.change(screen.getByLabelText('Booking closes'), { target: { value: '' } });
    await userEvent.click(screen.getByRole('button', { name: 'Save window' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Enter both booking dates.');
  });

  it.each([
    [{ kind: 'invalid', errors: { bookingCloses: 'Booking closes must be after it opens.' } }, 'Booking closes must be after it opens.'],
    [{ kind: 'forbidden' }, 'You do not have permission'],
    [{ kind: 'unauthenticated' }, 'Your session has expired'],
    [{ kind: 'duplicate' }, 'could not be saved'],
    [{ kind: 'notfound' }, 'could not be saved'],
  ])('shows the server outcome %j as an alert', async (result, text) => {
    show(makeApi({ update: vi.fn().mockResolvedValue(result) }));
    await screen.findByLabelText('Booking opens');
    await userEvent.click(screen.getByRole('button', { name: 'Save window' }));
    expect(await screen.findByRole('alert')).toHaveTextContent(text);
  });

  it('shows an alert when saving throws', async () => {
    show(makeApi({ update: vi.fn().mockRejectedValue(new Error('x')) }));
    await screen.findByLabelText('Booking opens');
    await userEvent.click(screen.getByRole('button', { name: 'Save window' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Could not save the booking window.');
    await waitFor(() => expect(screen.getByRole('button', { name: 'Save window' })).toBeEnabled());
  });

  it('registers routes after locations so the default redirect is unchanged', () => {
    const paths = routes.map((r) => r.path);
    expect(paths).toContain('/admin/seasons');
    expect(paths[0]).toBe('/admin/status');
  });
});

describe('defaultApi', () => {
  const stub = (status: number, body: unknown) =>
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ status, json: () => Promise.resolve(body) }));
  const signIn = () => sessionStorage.setItem(STAFF_SESSION_KEY, JSON.stringify({ accessToken: 't' }));

  it('returns unauthenticated without a session and sends the bearer token with one', async () => {
    expect(await defaultApi.load()).toEqual({ kind: 'unauthenticated' });
    signIn();
    stub(200, { seasons: [summer] });
    expect(await defaultApi.load()).toEqual({ kind: 'ok', seasons: [summer] });
    expect(fetch).toHaveBeenCalledWith('/api/v1/admin/seasons', expect.objectContaining({ headers: expect.objectContaining({ Authorization: 'Bearer t' }) }));
  });

  it('maps load statuses', async () => {
    signIn();
    stub(403, {});
    expect(await defaultApi.load()).toEqual({ kind: 'forbidden' });
    stub(401, {});
    expect(await defaultApi.load()).toEqual({ kind: 'unauthenticated' });
    stub(500, {});
    await expect(defaultApi.load()).rejects.toThrow();
  });

  it('puts the full season with the new window and maps update statuses', async () => {
    signIn();
    stub(200, summer);
    expect(await defaultApi.update(summer, '2027-04-01', '2027-06-01')).toEqual({ kind: 'ok', season: summer });
    const init = (fetch as unknown as ReturnType<typeof vi.fn>).mock.calls[0][1] as { method: string; body: string };
    expect(init.method).toBe('PUT');
    expect(JSON.parse(init.body)).toEqual({
      collection: 'Summer', year: 2027, bookingOpens: '2027-04-01', bookingCloses: '2027-06-01', serviceStart: '2027-06-01', serviceEnd: '2027-08-31',
    });
    stub(400, { errors: { bookingCloses: 'x' } });
    expect(await defaultApi.update(summer, 'a', 'b')).toEqual({ kind: 'invalid', errors: { bookingCloses: 'x' } });
    stub(409, {});
    expect(await defaultApi.update(summer, 'a', 'b')).toEqual({ kind: 'duplicate' });
    stub(404, {});
    expect(await defaultApi.update(summer, 'a', 'b')).toEqual({ kind: 'notfound' });
    stub(403, {});
    expect(await defaultApi.update(summer, 'a', 'b')).toEqual({ kind: 'forbidden' });
    stub(401, {});
    expect(await defaultApi.update(summer, 'a', 'b')).toEqual({ kind: 'unauthenticated' });
    stub(500, {});
    await expect(defaultApi.update(summer, 'a', 'b')).rejects.toThrow();
  });

  it('survives a non-JSON body', async () => {
    signIn();
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ status: 404, json: () => Promise.reject(new Error('no json')) }));
    expect(await defaultApi.update(summer, 'a', 'b')).toEqual({ kind: 'notfound' });
  });
});
