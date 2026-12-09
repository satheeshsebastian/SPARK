import { fireEvent, render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { Capacity, defaultApi, type CapacityApi } from './Capacity';
import type { CapacityGridDto } from './operationsApi';

afterEach(() => {
  vi.unstubAllGlobals();
  sessionStorage.clear();
});

const grid = (full = false): CapacityGridDto => ({
  locationId: 'l1', locationName: 'Plano',
  rows: [{ postalCode: '75074', cells: [{ date: '2026-12-14', booked: full ? 4 : 2, capacity: 4, full }, { date: '2026-12-15', booked: 1, capacity: 4, full: false }] }],
});

const makeApi = (grids: CapacityGridDto[] = [grid()], over: Partial<CapacityApi> = {}): CapacityApi => ({
  load: vi.fn().mockResolvedValue({ kind: 'ok', value: grids }),
  save: vi.fn().mockResolvedValue({ kind: 'ok', value: grid() }),
  ...over,
});

const show = (api: CapacityApi) => render(<MemoryRouter><Capacity api={api} /></MemoryRouter>);

describe('Capacity (SCR-048)', () => {
  it('shows the loading state first', () => {
    show(makeApi([], { load: () => new Promise(() => {}) }));
    expect(screen.getByText('Loading capacity...')).toBeInTheDocument();
  });

  it('shows booked over capacity per service area and date (AC-090)', async () => {
    show(makeApi());
    expect(await screen.findByRole('heading', { name: 'Capacity and service areas' })).toBeInTheDocument();
    expect(screen.getByRole('table', { name: 'Capacity by service area and date (visits)' })).toBeInTheDocument();
    expect(screen.getByText('2 / 4')).toBeInTheDocument();
    expect(screen.getByText('1 / 4')).toBeInTheDocument();
  });

  it('flags a full date and says new bookings are blocked (AC-090)', async () => {
    show(makeApi([grid(true)]));
    expect(await screen.findByText(/Plano 75074 is full on Dec 14\./)).toBeInTheDocument();
    expect(screen.getByText('full')).toBeInTheDocument();
  });

  it('saves capacity and confirms it', async () => {
    const api = makeApi();
    show(api);
    await screen.findByRole('heading', { name: 'Capacity and service areas' });
    fireEvent.change(screen.getByLabelText('Date'), { target: { value: '2026-12-16' } });
    await userEvent.type(screen.getByLabelText('Visits available'), '6');
    await userEvent.click(screen.getByRole('button', { name: 'Save capacity' }));
    expect(api.save).toHaveBeenCalledWith('l1', '75074', '2026-12-16', 6);
    expect(await screen.findByText('Capacity saved for Plano 75074 on Dec 16.')).toBeInTheDocument();
  });

  it('shows the server message when capacity is below the booked visits', async () => {
    show(makeApi([grid()], { save: vi.fn().mockResolvedValue({ kind: 'rule', code: 'CAPACITY_BELOW_BOOKED', message: 'Capacity cannot be below the 2 visits already booked.' }) }));
    await screen.findByRole('heading', { name: 'Capacity and service areas' });
    await userEvent.click(screen.getByRole('button', { name: 'Save capacity' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('already booked');
  });

  it('shows field errors', async () => {
    show(makeApi([grid()], { save: vi.fn().mockResolvedValue({ kind: 'invalid', errors: { date: 'Choose a date.' } }) }));
    await screen.findByRole('heading', { name: 'Capacity and service areas' });
    await userEvent.click(screen.getByRole('button', { name: 'Save capacity' }));
    expect(await screen.findByText('Choose a date.')).toBeInTheDocument();
  });

  it('shows the empty state', async () => {
    show(makeApi([]));
    expect(await screen.findByText('No service areas yet')).toBeInTheDocument();
  });

  it('shows forbidden and error states', async () => {
    const { unmount } = show(makeApi([], { load: vi.fn().mockResolvedValue({ kind: 'forbidden' }) }));
    expect(await screen.findByText('Not permitted (403)')).toBeInTheDocument();
    unmount();
    show(makeApi([], { load: vi.fn().mockRejectedValue(new Error('x')) }));
    expect(await screen.findByRole('alert')).toBeInTheDocument();
  });

  it('defaultApi loads the grid for each of the staff member\'s locations', async () => {
    sessionStorage.setItem('spark.staff.session', JSON.stringify({ accessToken: 'tok', locationIds: ['l1'] }));
    const fetchMock = vi.fn().mockResolvedValue({ status: 200, json: async () => grid() });
    vi.stubGlobal('fetch', fetchMock);
    const r = await defaultApi.load();
    expect(r).toEqual({ kind: 'ok', value: [grid()] });
    expect(fetchMock.mock.calls[0][0]).toBe('/api/v1/staff/capacity?locationId=l1');
  });
});
