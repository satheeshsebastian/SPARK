import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { Packages, defaultPackagesApi, formatMoney, type CatalogEntry, type PackagesApi } from './Packages';

export const entry = (over: Partial<CatalogEntry> = {}): CatalogEntry => ({
  id: 'p1', name: 'Fall Cozy Home', collection: 'Fall', imageUrl: 'https://cdn.example.com/fall.jpg', altText: 'Autumn porch with pumpkins',
  summary: 'Warm harvest tones', fromPrice: { interior: 39000, exterior: 29000 }, defaultRooms: 3, tiers: ['Essential', 'Signature', 'Premium'],
  roomTypes: ['Living room'], exteriorAreas: ['Porch'], interiorItems: ['Garland'], exteriorItems: ['Wreath'], ...over,
});

const spring = entry({ id: 'p2', name: 'Spring Blossom Welcome', collection: 'Spring', imageUrl: null, altText: null, fromPrice: { interior: 36000, exterior: null } });

function setup(api: PackagesApi) {
  render(<MemoryRouter><Packages api={api} /></MemoryRouter>);
  return userEvent.setup();
}

afterEach(() => vi.unstubAllGlobals());

describe('Packages (SCR-009)', () => {
  it('shows a loading state then packages grouped by collection with image alt, starting prices and tiers', async () => {
    setup({ list: () => Promise.resolve({ count: 2, packages: [spring, entry()] }) });

    expect(screen.getByText('Loading packages...')).toBeInTheDocument();
    expect(await screen.findByRole('heading', { name: 'Seasonal packages' })).toBeInTheDocument();
    const groups = screen.getAllByRole('region').map((r) => r.getAttribute('aria-label')).filter((l) => l?.endsWith('collection'));
    expect(groups).toEqual(['Fall collection', 'Spring collection']);
    const fall = screen.getByRole('region', { name: 'Fall collection' });
    expect(within(fall).getByRole('img', { name: 'Autumn porch with pumpkins' })).toBeInTheDocument();
    expect(within(fall).getByText('$390.00')).toBeInTheDocument();
    expect(within(fall).getByText('$290.00')).toBeInTheDocument();
    expect(within(fall).getByText(/Tiers: Essential, Signature, Premium/)).toBeInTheDocument();
    expect(within(fall).getByRole('link', { name: 'View contents of Fall Cozy Home' })).toHaveAttribute('href', '/packages/p1');
  });

  it('uses a labelled placeholder when a package has no image and omits a missing part price', async () => {
    setup({ list: () => Promise.resolve({ count: 1, packages: [spring] }) });

    expect(await screen.findByRole('img', { name: 'Spring Blossom Welcome photo placeholder' })).toBeInTheDocument();
    expect(screen.queryByText(/Exterior from/)).not.toBeInTheDocument();
  });

  it('filters by collection chip and shows the empty state when the collection has no packages', async () => {
    const user = setup({ list: () => Promise.resolve({ count: 1, packages: [entry()] }) });
    await screen.findByRole('heading', { name: 'Seasonal packages' });

    await user.click(screen.getByRole('button', { name: 'Summer' }));

    expect(screen.getByRole('button', { name: 'Summer' })).toHaveAttribute('aria-pressed', 'true');
    expect(screen.getByRole('heading', { name: 'No packages in this collection yet' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'All' }));
    expect(screen.getByRole('heading', { name: 'Fall Cozy Home' })).toBeInTheDocument();
  });

  it('shows the empty state when no package is bookable', async () => {
    setup({ list: () => Promise.resolve({ count: 0, packages: [] }) });

    expect(await screen.findByRole('region', { name: 'Package catalog: empty state' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Ask for a custom quote' })).toBeInTheDocument();
  });

  it('shows an error with retry and recovers', async () => {
    const list = vi.fn().mockRejectedValueOnce(new Error('x')).mockResolvedValueOnce({ count: 1, packages: [entry()] });
    const user = setup({ list });

    expect(await screen.findByRole('alert')).toHaveTextContent('We could not load the packages');
    await user.click(screen.getByRole('button', { name: 'Retry' }));

    expect(await screen.findByRole('heading', { name: 'Fall Cozy Home' })).toBeInTheDocument();
    expect(list).toHaveBeenCalledTimes(2);
  });

  it('default api requests the public catalog endpoint with filters and fails on a non-ok response', async () => {
    const fetchMock = vi.fn().mockResolvedValueOnce({ ok: true, json: () => Promise.resolve({ count: 0, packages: [] }) }).mockResolvedValueOnce({ ok: false });
    vi.stubGlobal('fetch', fetchMock);

    await defaultPackagesApi.list({ season: 'Fall', style: 'cozy', roomType: '' });
    await expect(defaultPackagesApi.list()).rejects.toThrow();

    expect(fetchMock.mock.calls[0][0]).toBe('/api/v1/catalog/packages?season=Fall&style=cozy');
    expect(fetchMock.mock.calls[1][0]).toBe('/api/v1/catalog/packages');
  });

  it('formats minor units as dollars', () => {
    expect(formatMoney(39000)).toBe('$390.00');
    expect(formatMoney(5)).toBe('$0.05');
  });
});
