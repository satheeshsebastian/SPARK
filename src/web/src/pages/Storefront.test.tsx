import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { describe, expect, it, vi } from 'vitest';
import type { CatalogEntry, PackagesApi } from './Packages';
import { Storefront, collectionCards } from './Storefront';

const pkg = (over: Partial<CatalogEntry> = {}): CatalogEntry => ({
  id: 'p1', name: 'Fall Cozy Home', collection: 'Fall', imageUrl: null, altText: null, summary: 'Warm harvest tones',
  fromPrice: { interior: 39000, exterior: 29000 }, defaultRooms: 3, tiers: ['Essential'], roomTypes: [], exteriorAreas: [],
  interiorItems: [], exteriorItems: [], ...over,
});

function setup(api: PackagesApi) {
  render(<MemoryRouter><Storefront api={api} /></MemoryRouter>);
  return userEvent.setup();
}

describe('Storefront (SCR-001)', () => {
  it('shows a loading state first', () => {
    setup({ list: () => new Promise(() => {}) });
    expect(screen.getByRole('status')).toHaveAttribute('aria-busy', 'true');
  });

  it('shows one card per open collection in season order with browse, sign in and gallery actions', async () => {
    const spring = pkg({ id: 'p2', name: 'Spring Blossom Welcome', collection: 'Spring', summary: 'Fresh florals' });
    const second = pkg({ id: 'p3', name: 'Fall Second' });
    setup({ list: () => Promise.resolve({ count: 3, packages: [spring, pkg(), second] }) });

    expect(await screen.findByRole('heading', { name: 'Seasonal decorating, done for you', level: 1 })).toBeInTheDocument();
    const cards = screen.getAllByRole('heading', { level: 3 }).map((h) => h.textContent);
    expect(cards).toEqual(['Fall Cozy Home', 'Spring Blossom Welcome']);
    expect(screen.getByRole('link', { name: 'Browse packages' })).toHaveAttribute('href', '/packages');
    expect(screen.getByRole('link', { name: 'Sign in' })).toHaveAttribute('href', '/signin');
    expect(screen.getByRole('link', { name: 'See the gallery' })).toHaveAttribute('href', '/gallery');
    expect(screen.getAllByRole('listitem').map((l) => l.textContent)).toEqual(expect.arrayContaining(['Pick a package', 'Book and pay']));
  });

  it('shows the empty state when no collection is open', async () => {
    setup({ list: () => Promise.resolve({ count: 0, packages: [] }) });

    expect(await screen.findByRole('heading', { name: 'No collection is open for booking right now' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Open the gallery' })).toHaveAttribute('href', '/gallery');
  });

  it('shows the error state and retries', async () => {
    const list = vi.fn<PackagesApi['list']>().mockRejectedValueOnce(new Error('boom')).mockResolvedValueOnce({ count: 1, packages: [pkg()] });
    const user = setup({ list });

    expect(await screen.findByRole('alert')).toHaveTextContent('We could not load the collections.');
    await user.click(screen.getByRole('button', { name: 'Retry' }));
    expect(await screen.findByRole('heading', { name: 'Seasonal decorating, done for you' })).toBeInTheDocument();
    expect(list).toHaveBeenCalledTimes(2);
  });

  it('collectionCards ignores unknown collections', () => {
    expect(collectionCards([pkg({ collection: 'Winter' })])).toEqual([]);
  });
});
