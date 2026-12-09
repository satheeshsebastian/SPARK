import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { describe, expect, it, vi } from 'vitest';
import { Gallery } from './Gallery';
import type { CatalogEntry, CatalogFilters, PackagesApi } from './Packages';

const base: CatalogEntry = {
  id: 'p1', name: 'Fall Cozy Home', collection: 'Fall', imageUrl: 'https://cdn.example.com/fall.jpg', altText: 'Autumn porch',
  summary: '', fromPrice: { interior: 39000, exterior: 29000 }, defaultRooms: 3, tiers: ['Essential'],
  roomTypes: ['Living room', 'Bedroom'], exteriorAreas: ['Porch'], interiorItems: ['Garland', 'Pillows'], exteriorItems: ['Wreath'],
};
const summer: CatalogEntry = { ...base, id: 'p2', name: 'Summer Coastal Patio', collection: 'Summer', imageUrl: null, altText: null, roomTypes: ['Dining room'], exteriorAreas: ['Patio'] };

/** Fake server: filters like the real endpoint (season, room type, exterior area, style). */
function server(): PackagesApi & { list: ReturnType<typeof vi.fn> } {
  const list = vi.fn((f: CatalogFilters = {}) => {
    const packages = [base, summer].filter(
      (p) =>
        (!f.season || p.collection === f.season) &&
        (!f.roomType || p.roomTypes.includes(f.roomType)) &&
        (!f.exteriorArea || p.exteriorAreas.includes(f.exteriorArea)) &&
        (!f.style || p.name.toLowerCase().includes(f.style.toLowerCase())),
    );
    return Promise.resolve({ count: packages.length, packages });
  });
  return { list };
}

function setup(api: PackagesApi) {
  render(<MemoryRouter><Gallery api={api} /></MemoryRouter>);
  return userEvent.setup();
}

describe('Gallery (SCR-010)', () => {
  it('shows loading, then one card per part with alt text, includes, a result count and links to the detail', async () => {
    setup(server());

    expect(screen.getByText('Loading gallery...')).toBeInTheDocument();
    expect(await screen.findByText('2 packages match')).toBeInTheDocument();
    expect(screen.getByText('Fall Cozy Home: Interior')).toBeInTheDocument();
    expect(screen.getByText('Fall Cozy Home: Exterior')).toBeInTheDocument();
    expect(screen.getAllByRole('img', { name: 'Autumn porch' })).toHaveLength(2);
    expect(screen.getAllByText('Includes: Garland, Pillows')).toHaveLength(2);
    expect(screen.getAllByRole('link', { name: 'Full contents and quantities of Fall Cozy Home' })[0]).toHaveAttribute('href', '/packages/p1');
  });

  it('filters by season and updates the result count', async () => {
    const api = server();
    const user = setup(api);
    await screen.findByText('2 packages match');

    await user.selectOptions(screen.getByLabelText('Season'), 'Summer');

    expect(await screen.findByText('1 package matches')).toBeInTheDocument();
    expect(screen.queryByText('Fall Cozy Home: Interior')).not.toBeInTheDocument();
    expect(api.list).toHaveBeenLastCalledWith({ season: 'Summer' });
  });

  it('filters by room type, exterior area and style', async () => {
    const user = setup(server());
    await screen.findByText('2 packages match');

    await user.selectOptions(screen.getByLabelText('Room type'), 'Bedroom');
    expect(await screen.findByText('1 package matches')).toBeInTheDocument();
    await user.selectOptions(screen.getByLabelText('Exterior area'), 'Porch');
    expect(await screen.findByText('1 package matches')).toBeInTheDocument();
    await user.type(screen.getByLabelText('Style'), 'zzz');

    expect(await screen.findByRole('heading', { name: 'Nothing matches this filter' })).toBeInTheDocument();
    expect(screen.getByText('0 packages match')).toBeInTheDocument();
  });

  it('clear filter in the empty state restores every package', async () => {
    const user = setup(server());
    await screen.findByText('2 packages match');
    await user.type(screen.getByLabelText('Style'), 'zzz');
    await screen.findByRole('heading', { name: 'Nothing matches this filter' });

    await user.click(screen.getByRole('button', { name: 'Clear filter' }));

    expect(await screen.findByText('2 packages match')).toBeInTheDocument();
    expect(screen.getByLabelText('Style')).toHaveValue('');
  });

  it('chips show only the interior or exterior cards', async () => {
    const user = setup(server());
    await screen.findByText('2 packages match');

    await user.click(screen.getByRole('button', { name: 'Exterior' }));

    expect(screen.getByRole('button', { name: 'Exterior' })).toHaveAttribute('aria-pressed', 'true');
    expect(screen.queryByText('Fall Cozy Home: Interior')).not.toBeInTheDocument();
    expect(screen.getByText('Fall Cozy Home: Exterior')).toBeInTheDocument();
  });

  it('shows an error with retry when the gallery cannot load', async () => {
    const list = vi.fn().mockRejectedValueOnce(new Error('x')).mockResolvedValueOnce({ count: 1, packages: [base] });
    const user = setup({ list });

    expect(await screen.findByRole('alert')).toHaveTextContent('We could not load the gallery');
    await user.click(screen.getByRole('button', { name: 'Retry' }));

    await waitFor(() => expect(screen.getByText('1 package matches')).toBeInTheDocument());
  });
});
