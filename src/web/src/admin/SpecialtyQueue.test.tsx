import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { SpecialtyQueue, defaultApi, type SpecialtyApi } from './SpecialtyQueue';
import type { SpecialtyDto } from './operationsApi';

afterEach(() => {
  vi.unstubAllGlobals();
  sessionStorage.clear();
});

const req = (over: Partial<SpecialtyDto> = {}): SpecialtyDto => ({
  id: 'r1', reference: 'SQ-0001', customer: 'Jordan Rivera', what: 'Other', detail: '12-ft entry tree', status: 'NEEDS_QUOTE', quote: null,
  locationId: 'l1', locationName: 'Plano', ...over,
});

const makeApi = (items: SpecialtyDto[] = [req()], over: Partial<SpecialtyApi> = {}): SpecialtyApi => ({
  list: vi.fn().mockResolvedValue({ kind: 'ok', value: items }),
  quote: vi.fn().mockResolvedValue({ kind: 'ok', value: req({ status: 'QUOTED' }) }),
  ...over,
});

const show = (api: SpecialtyApi) => render(<MemoryRouter><SpecialtyQueue api={api} /></MemoryRouter>);

describe('SpecialtyQueue (SCR-043)', () => {
  it('shows the loading state first', () => {
    show(makeApi([], { list: () => new Promise(() => {}) }));
    expect(screen.getByText('Loading requests...')).toBeInTheDocument();
  });

  it('lists requests with their status', async () => {
    show(makeApi([req(), req({ id: 'r2', reference: 'SQ-0002', status: 'QUOTED', quote: { amount: 340, minor: 34000, currency: 'USD' } })]));
    expect(await screen.findByRole('heading', { name: 'Specialty quote requests' })).toBeInTheDocument();
    expect(screen.getByText('Needs quote')).toBeInTheDocument();
    expect(screen.getByText('Quoted $340.00')).toBeInTheDocument();
  });

  it('sends a quote and reloads the queue', async () => {
    const api = makeApi();
    show(api);
    await userEvent.type(await screen.findByLabelText('Quote amount'), '340');
    await userEvent.click(screen.getByRole('button', { name: 'Send quote' }));
    expect(api.quote).toHaveBeenCalledWith('r1', 34000);
    expect(api.list).toHaveBeenCalledTimes(2);
  });

  it('requires a positive amount before calling the API', async () => {
    const api = makeApi();
    show(api);
    await userEvent.click(await screen.findByRole('button', { name: 'Send quote' }));
    expect(await screen.findByText('Enter a quote amount greater than zero.')).toBeInTheDocument();
    expect(api.quote).not.toHaveBeenCalled();
  });

  it('shows a failure message when the quote is refused', async () => {
    show(makeApi([req()], { quote: vi.fn().mockResolvedValue({ kind: 'forbidden' }) }));
    await userEvent.type(await screen.findByLabelText('Quote amount'), '10');
    await userEvent.click(screen.getByRole('button', { name: 'Send quote' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Not permitted');
  });

  it('shows the empty state', async () => {
    show(makeApi([]));
    expect(await screen.findByText('No open requests')).toBeInTheDocument();
    expect(screen.getByText('New requests appear when customers flag a custom quote.')).toBeInTheDocument();
  });

  it('shows forbidden and error states', async () => {
    const { unmount } = show(makeApi([], { list: vi.fn().mockResolvedValue({ kind: 'forbidden' }) }));
    expect(await screen.findByText('Not permitted (403)')).toBeInTheDocument();
    unmount();
    show(makeApi([], { list: vi.fn().mockRejectedValue(new Error('x')) }));
    expect(await screen.findByRole('alert')).toBeInTheDocument();
  });

  it('defaultApi posts the quote in minor units', async () => {
    sessionStorage.setItem('spark.staff.session', JSON.stringify({ accessToken: 'tok' }));
    const fetchMock = vi.fn().mockResolvedValue({ status: 200, json: async () => req({ status: 'QUOTED' }) });
    vi.stubGlobal('fetch', fetchMock);
    await defaultApi.quote('r1', 34000);
    expect(fetchMock.mock.calls[0][0]).toBe('/api/v1/staff/specialty-requests/r1/quote');
    expect(JSON.parse((fetchMock.mock.calls[0][1] as RequestInit).body as string)).toEqual({ amountMinor: 34000 });
  });
});
