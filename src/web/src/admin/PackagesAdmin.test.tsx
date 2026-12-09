import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { describe, expect, it, vi } from 'vitest';
import { PackagesAdmin, shortDate, windowLabel, type ApiResult, type PackageDetail, type PackageSummary, type PackagesApi, type SeasonDto } from './PackagesAdmin';

const season: SeasonDto = { id: 's1', collection: 'Fall', year: 2026, bookingOpens: '2026-08-15', bookingCloses: '2026-11-15', serviceStart: '2026-09-01', serviceEnd: '2026-12-01' };
const pkg = (over: Partial<PackageSummary> = {}): PackageSummary => ({
  id: 'p1', name: 'Fall Glow', collection: 'Fall', seasonWindowId: 's1', defaultRooms: 3, maxRooms: 8, status: 'PUBLISHED', version: 1, ...over,
});
const ok = <T,>(value: T): Promise<ApiResult<T>> => Promise.resolve({ kind: 'ok', value });

function api(over: Partial<PackagesApi> = {}): PackagesApi {
  return {
    list: vi.fn(() => ok([pkg(), pkg({ id: 'p2', name: 'Spring Draft', status: 'DRAFT', seasonWindowId: null })])),
    seasons: vi.fn(() => ok([season])),
    retire: vi.fn(() => ok({ ...pkg(), status: 'RETIRED', version: 2 } as unknown as PackageDetail)),
    ...({} as Partial<PackagesApi>),
    ...over,
  } as PackagesApi;
}

const renderIt = (a: PackagesApi) => render(<MemoryRouter><PackagesAdmin api={a} /></MemoryRouter>);

describe('PackagesAdmin (SCR-053)', () => {
  it('shouldFormatWindowsWithoutTimeZoneShift', () => {
    expect(shortDate('2026-08-15')).toBe('Aug 15');
    expect(windowLabel([season], 's1')).toBe('Aug 15 - Nov 15');
    expect(windowLabel([season], null)).toBe('Not set');
  });

  it('shouldShowLoadingFirst', () => {
    renderIt(api({ list: () => new Promise(() => {}) }));
    expect(screen.getByRole('status')).toHaveAttribute('aria-busy', 'true');
  });

  it('shouldListPackagesWithWindowAndStatus', async () => {
    renderIt(api());
    expect(await screen.findByRole('heading', { name: 'Packages' })).toBeInTheDocument();
    const row = screen.getByRole('row', { name: /Fall Glow/ });
    expect(within(row).getByText('Aug 15 - Nov 15')).toBeInTheDocument();
    expect(within(row).getByText('published')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'New package' })).toHaveAttribute('href', '/admin/packages/new');
  });

  it('shouldShowEmptyState', async () => {
    renderIt(api({ list: () => ok([]) }));
    expect(await screen.findByText('No packages yet')).toBeInTheDocument();
    expect(screen.getByText('Create a package from catalog items.')).toBeInTheDocument();
  });

  it('shouldShowErrorWhenLoadFails', async () => {
    renderIt(api({ list: () => Promise.reject(new Error('x')) }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Could not load packages');
  });

  it('shouldShowForbiddenForNonAdmin', async () => {
    renderIt(api({ list: () => Promise.resolve({ kind: 'forbidden' }) }));
    expect(await screen.findByText(/Not permitted/)).toBeInTheDocument();
  });

  it('shouldPromptSignInWhenUnauthenticated', async () => {
    renderIt(api({ list: () => Promise.resolve({ kind: 'unauthenticated' }) }));
    expect(await screen.findByRole('link', { name: 'Staff sign-in' })).toBeInTheDocument();
  });

  it('shouldRetirePublishedPackageOnly', async () => {
    const a = api();
    renderIt(a);
    await screen.findByRole('heading', { name: 'Packages' });
    expect(screen.getAllByRole('button', { name: /Retire/ })).toHaveLength(1);
    await userEvent.click(screen.getByRole('button', { name: /Retire Fall Glow/ }));
    expect(a.retire).toHaveBeenCalledWith('p1');
    expect(await screen.findByRole('status')).toHaveTextContent('Fall Glow is retired');
    await waitFor(() => expect(screen.queryByRole('button', { name: /Retire/ })).toBeNull());
    expect(screen.getByText('retired')).toBeInTheDocument();
  });

  it('shouldReportRetireConflict', async () => {
    renderIt(api({ retire: () => Promise.resolve({ kind: 'conflict' }) }));
    await screen.findByRole('heading', { name: 'Packages' });
    await userEvent.click(screen.getByRole('button', { name: /Retire Fall Glow/ }));
    expect(await screen.findByRole('alert')).toHaveTextContent('cannot be retired');
  });
});
