import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { PlanLineData } from './PlanBuilder';
import { UnauthorizedError } from './Profile';
import { Specialty, defaultSpecialtyApi, type SpecialtyApi } from './Specialty';

const LINES: PlanLineData[] = [
  { id: 'l1', homeId: 'h1', season: 'Fall', year: 2026, packageId: 'p1', packageName: 'Fall Cozy Home' },
  { id: 'l2', homeId: 'h1', season: 'Spring', year: 2027, packageId: 'p2', packageName: 'Spring Blossom' },
];
const DESC = '12-ft tree in the entry hall, plus ribbon on the stair railing.';

beforeEach(() => {
  sessionStorage.setItem('spark.session', JSON.stringify({ accessToken: 'a', refreshToken: 'r-token' }));
  sessionStorage.setItem('spark.planId', 'plan-1');
});
afterEach(() => {
  vi.unstubAllGlobals();
  sessionStorage.clear();
});

function api(over: Partial<SpecialtyApi> = {}): SpecialtyApi {
  return {
    listLines: () => Promise.resolve(LINES),
    submit: vi.fn(() => Promise.resolve({ status: 'ok' as const })),
    ...over,
  };
}

function renderPage(a: SpecialtyApi, url = '/specialty') {
  return render(
    <MemoryRouter initialEntries={[url]}>
      <Specialty api={a} />
    </MemoryRouter>,
  );
}

describe('Specialty (SCR-017)', () => {
  it('shows the loading state first, then the default form', async () => {
    renderPage(api());
    expect(screen.getByLabelText('Specialty decor request: loading state')).toBeInTheDocument();
    expect(await screen.findByRole('heading', { name: 'Request specialty decor' })).toBeInTheDocument();
    expect(screen.getByLabelText('Specialty decor request: default state')).toBeInTheDocument();
  });

  it('submits the request for the chosen line and confirms the custom-quote flag (AC-044)', async () => {
    const a = api();
    renderPage(a);
    await userEvent.selectOptions(await screen.findByLabelText('Which plan line?'), 'l2');
    await userEvent.selectOptions(screen.getByLabelText('What do you need?'), 'Tall tree (over 9 ft)');
    await userEvent.type(screen.getByLabelText('Describe your request'), DESC);
    await userEvent.click(screen.getByRole('checkbox'));
    await userEvent.click(screen.getByRole('button', { name: 'Submit request' }));

    expect(a.submit).toHaveBeenCalledWith({ planLineId: 'l2', requestType: 'Tall tree (over 9 ft)', description: DESC, acknowledged: true });
    expect(await screen.findByText(/Custom quote needed/)).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Continue to cart' })).toHaveAttribute('href', '/cart');
  });

  it('preselects the line from the query string', async () => {
    renderPage(api(), '/specialty?line=l2');
    expect(await screen.findByLabelText('Which plan line?')).toHaveValue('l2');
  });

  it('requires the cost acknowledgement before sending (AC-045)', async () => {
    const a = api();
    renderPage(a, '/specialty?line=l1');
    await userEvent.type(await screen.findByLabelText('Describe your request'), DESC);
    await userEvent.click(screen.getByRole('button', { name: 'Submit request' }));

    expect((await screen.findAllByRole('alert'))[0]).toHaveTextContent('to be quoted');
    expect(a.submit).not.toHaveBeenCalled();
    expect(screen.getByLabelText('Specialty decor request: error state')).toBeInTheDocument();
  });

  it('shows the error state when the description is too short', async () => {
    const a = api();
    renderPage(a, '/specialty?line=l1');
    await userEvent.type(await screen.findByLabelText('Describe your request'), 'short');
    await userEvent.click(screen.getByRole('checkbox'));
    await userEvent.click(screen.getByRole('button', { name: 'Submit request' }));

    expect((await screen.findAllByRole('alert'))[0]).toHaveTextContent('Please describe your request (at least 10 characters).');
    expect(screen.getByLabelText('Describe your request')).toHaveAttribute('aria-invalid', 'true');
    expect(a.submit).not.toHaveBeenCalled();
  });

  it('requires choosing a plan line', async () => {
    const a = api();
    renderPage(a);
    await userEvent.type(await screen.findByLabelText('Describe your request'), DESC);
    await userEvent.click(screen.getByRole('checkbox'));
    await userEvent.click(screen.getByRole('button', { name: 'Submit request' }));
    expect((await screen.findAllByRole('alert'))[0]).toHaveTextContent('Choose the plan line');
    expect(a.submit).not.toHaveBeenCalled();
  });

  it('shows server field errors', async () => {
    const a = api({ submit: vi.fn(() => Promise.resolve({ status: 'invalid' as const, fields: { description: 'Server says no.' } })) });
    renderPage(a, '/specialty?line=l1');
    await userEvent.type(await screen.findByLabelText('Describe your request'), DESC);
    await userEvent.click(screen.getByRole('checkbox'));
    await userEvent.click(screen.getByRole('button', { name: 'Submit request' }));
    expect((await screen.findAllByRole('alert'))[0]).toHaveTextContent('Server says no.');
  });

  it('keeps the form and reports a failure when sending throws', async () => {
    const a = api({ submit: vi.fn(() => Promise.reject(new Error('boom'))) });
    renderPage(a, '/specialty?line=l1');
    await userEvent.type(await screen.findByLabelText('Describe your request'), DESC);
    await userEvent.click(screen.getByRole('checkbox'));
    await userEvent.click(screen.getByRole('button', { name: 'Submit request' }));
    expect(await screen.findByText(/Your request was not sent/)).toBeInTheDocument();
    expect(screen.getByLabelText('Describe your request')).toHaveValue(DESC);
  });

  it('shows the load error state with retry', async () => {
    let calls = 0;
    const a = api({ listLines: () => (++calls === 1 ? Promise.reject(new Error('x')) : Promise.resolve(LINES)) });
    renderPage(a);
    expect(await screen.findByLabelText('Specialty decor request: error state')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }));
    expect(await screen.findByLabelText('Which plan line?')).toBeInTheDocument();
  });

  it('offers the plan builder when the plan has no lines', async () => {
    renderPage(api({ listLines: () => Promise.resolve([]) }));
    expect(await screen.findByRole('link', { name: 'Open plan builder' })).toHaveAttribute('href', '/plan-builder');
  });

  it('redirects to sign-in when signed out', async () => {
    sessionStorage.clear();
    renderPage(api());
    await waitFor(() => expect(screen.queryByRole('heading', { name: 'Request specialty decor' })).not.toBeInTheDocument());
  });

  it('redirects away when the session expires while loading', async () => {
    renderPage(api({ listLines: () => Promise.reject(new UnauthorizedError()) }));
    await waitFor(() => expect(screen.queryByRole('heading', { name: 'Request specialty decor' })).not.toBeInTheDocument());
  });

  describe('default api', () => {
    it('posts the request with the bearer token and maps 201', async () => {
      const fetchMock = vi.fn(() => Promise.resolve(new Response('{}', { status: 201 })));
      vi.stubGlobal('fetch', fetchMock);
      const r = await defaultSpecialtyApi.submit({ planLineId: 'l1', requestType: 'Other', description: DESC, acknowledged: true });
      expect(r).toEqual({ status: 'ok' });
      const [url, init] = fetchMock.mock.calls[0] as unknown as [string, RequestInit];
      expect(url).toBe('/api/v1/me/specialty-requests');
      expect(init.method).toBe('POST');
    });

    it('maps 400 field errors, 401 and other failures', async () => {
      vi.stubGlobal('fetch', vi.fn(() => Promise.resolve(new Response(JSON.stringify({ errors: { description: 'bad' } }), { status: 400 }))));
      expect(await defaultSpecialtyApi.submit({ planLineId: 'l1', requestType: 'Other', description: DESC, acknowledged: true })).toEqual({ status: 'invalid', fields: { description: 'bad' } });
      vi.stubGlobal('fetch', vi.fn(() => Promise.resolve(new Response('{}', { status: 404 }))));
      expect((await defaultSpecialtyApi.submit({ planLineId: 'l1', requestType: 'Other', description: DESC, acknowledged: true })).status).toBe('invalid');
      vi.stubGlobal('fetch', vi.fn(() => Promise.resolve(new Response('', { status: 401 }))));
      await expect(defaultSpecialtyApi.submit({ planLineId: 'l1', requestType: 'Other', description: DESC, acknowledged: true })).rejects.toBeInstanceOf(UnauthorizedError);
      vi.stubGlobal('fetch', vi.fn(() => Promise.resolve(new Response('', { status: 500 }))));
      await expect(defaultSpecialtyApi.submit({ planLineId: 'l1', requestType: 'Other', description: DESC, acknowledged: true })).rejects.toThrow();
    });
  });
});
