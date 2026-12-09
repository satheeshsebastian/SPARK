import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { PackageDetail, defaultPackageDetailApi, type PackageDetailApi, type PackageDetailData } from './PackageDetail';

const tiers = [
  { id: 't1', code: 'ESSENTIAL', name: 'Essential', description: null, qualityRules: null },
  { id: 't2', code: 'SIGNATURE', name: 'Signature', description: 'Our most popular tier', qualityRules: null },
  { id: 't3', code: 'PREMIUM', name: 'Premium', description: null, qualityRules: 'Hand-finished' },
];
const per = (q: number[], notes: (string | null)[]) => tiers.map((t, i) => ({ tierId: t.id, quantity: q[i], qualityNote: notes[i] }));

const data: PackageDetailData = {
  id: 'p1', name: 'Fall Cozy Home', collection: 'Fall', description: 'Warm harvest tones', imageUrl: 'https://cdn.example.com/f.jpg', altText: 'Autumn porch',
  defaultRooms: 3, maxRooms: 5, configVersion: 4, tiers,
  parts: [
    {
      kind: 'INTERIOR',
      scopes: [{ refId: 'r1', name: 'Living room', optional: false, optionalPrice: null, items: [
        { catalogItemId: 'i1', name: 'Mantel garland', unit: 'each', perTier: per([1, 2, 3], ['Standard', 'Rich', 'Luxe']) },
      ] }],
      prices: [
        { tierId: 't1', basePrice: 39000, extraRoomPrice: 9500 },
        { tierId: 't2', basePrice: 56000, extraRoomPrice: 13000 },
        { tierId: 't3', basePrice: 78000, extraRoomPrice: 18000 },
      ],
    },
    {
      kind: 'EXTERIOR',
      scopes: [{ refId: 'a1', name: 'Yard', optional: true, optionalPrice: 4500, items: [
        { catalogItemId: 'i2', name: 'Yard stakes', unit: 'each', perTier: per([4, 6, 10], [null, null, null]) },
      ] }],
      prices: [
        { tierId: 't1', basePrice: 29000, extraRoomPrice: null },
        { tierId: 't2', basePrice: 43000, extraRoomPrice: null },
        { tierId: 't3', basePrice: 62000, extraRoomPrice: null },
      ],
    },
  ],
  addOns: [{ id: 'a', name: 'Extra wreath', price: 1500, maxQuantity: 4 }],
  restrictions: ['Interior covers 3 rooms by default; at most 5 rooms per order.'],
};

function setup(api: PackageDetailApi, id = 'p1') {
  render(
    <MemoryRouter initialEntries={[`/packages/${id}`]}>
      <Routes>
        <Route path="/packages/:id" element={<PackageDetail api={api} />} />
        <Route path="/packages" element={<h1>Catalog page</h1>} />
      </Routes>
    </MemoryRouter>,
  );
  return userEvent.setup();
}

afterEach(() => vi.unstubAllGlobals());

describe('PackageDetail (SCR-011)', () => {
  it('shows loading, then both parts with items, default rooms, extra-room price, add-ons, restrictions and alt text', async () => {
    const get = vi.fn().mockResolvedValue(data);
    setup({ get });

    expect(screen.getByText('Loading package contents...')).toBeInTheDocument();
    expect(await screen.findByRole('heading', { name: 'Fall Cozy Home' })).toBeInTheDocument();
    expect(get).toHaveBeenCalledWith('p1');
    expect(screen.getByRole('img', { name: 'Autumn porch' })).toBeInTheDocument();
    expect(screen.getByText('Interior: Living room')).toBeInTheDocument();
    expect(screen.getByText('Exterior: Yard (optional area)')).toBeInTheDocument();
    expect(screen.getByText(/Includes/)).toHaveTextContent('Includes 3 rooms');
    expect(screen.getByText(/\(\$130\.00\)/)).toBeInTheDocument();
    expect(screen.getByText(/Extra wreath: \$15\.00 each/)).toBeInTheDocument();
    expect(screen.getByText(/at most 5 rooms per order/)).toBeInTheDocument();
    expect(screen.getByRole('radio', { name: 'Signature' })).toBeChecked();
  });

  it('switches tier without reloading: quantities, quality notes and part prices follow the tier', async () => {
    const get = vi.fn().mockResolvedValue(data);
    const user = setup({ get });
    await screen.findByRole('heading', { name: 'Fall Cozy Home' });
    const table = screen.getByRole('table');
    expect(within(table).getByText('Signature qty')).toBeInTheDocument();
    expect(within(table).getByText('Rich')).toBeInTheDocument();
    expect(screen.getByText('$990.00')).toBeInTheDocument(); // 560 + 430

    await user.click(screen.getByRole('radio', { name: 'Premium' }));

    expect(within(table).getByText('Premium qty')).toBeInTheDocument();
    expect(within(table).getByText('Luxe')).toBeInTheDocument();
    expect(within(table).getByText('10')).toBeInTheDocument();
    expect(screen.getByText('$1,400.00')).toBeInTheDocument(); // 780 + 620
    await user.click(screen.getByRole('radio', { name: 'Essential' }));
    expect(within(table).getByText('Standard')).toBeInTheDocument();
    expect(screen.getByText('$680.00')).toBeInTheDocument(); // 390 + 290
    expect(get).toHaveBeenCalledTimes(1);
  });

  it('scope choice shows only the chosen part and its price', async () => {
    const user = setup({ get: () => Promise.resolve(data) });
    await screen.findByRole('heading', { name: 'Fall Cozy Home' });

    await user.click(screen.getByRole('radio', { name: 'Exterior only' }));

    expect(screen.queryByText('Interior: Living room')).not.toBeInTheDocument();
    expect(screen.queryByRole('group', { name: 'Interior rooms' })).not.toBeInTheDocument();
    expect(screen.getAllByText('$430.00').length).toBeGreaterThan(0);
  });

  it('room stepper adds extra-room price and respects the minimum and maximum', async () => {
    const user = setup({ get: () => Promise.resolve(data) });
    await screen.findByRole('heading', { name: 'Fall Cozy Home' });
    const fewer = screen.getByRole('button', { name: 'Fewer rooms' });
    const more = screen.getByRole('button', { name: 'More rooms' });
    expect(fewer).toBeDisabled();

    await user.click(more);
    await user.click(more);
    expect(more).toBeDisabled();

    expect(screen.getByText('$1,250.00')).toBeInTheDocument(); // 560 + 2*130 + 430
    await user.click(fewer);
    expect(screen.getByText('$1,120.00')).toBeInTheDocument();
  });

  it('shows the retired state when the package is not available', async () => {
    setup({ get: () => Promise.resolve(null) });

    expect(await screen.findByRole('region', { name: 'Package detail: retired state' })).toBeInTheDocument();
    expect(screen.getByText(/No longer available/)).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'See current packages' })).toHaveAttribute('href', '/packages');
  });

  it('shows the error state with a link back to the catalog', async () => {
    setup({ get: () => Promise.reject(new Error('x')) });

    expect(await screen.findByRole('alert')).toHaveTextContent('We could not load this package');
    expect(screen.getByRole('link', { name: 'Back to packages' })).toBeInTheDocument();
  });

  it('default api maps 404 to null, ok to data and other statuses to an error', async () => {
    const fetchMock = vi.fn()
      .mockResolvedValueOnce({ status: 404, ok: false })
      .mockResolvedValueOnce({ status: 200, ok: true, json: () => Promise.resolve(data) })
      .mockResolvedValueOnce({ status: 500, ok: false });
    vi.stubGlobal('fetch', fetchMock);

    expect(await defaultPackageDetailApi.get('x')).toBeNull();
    expect((await defaultPackageDetailApi.get('p1'))?.name).toBe('Fall Cozy Home');
    await expect(defaultPackageDetailApi.get('p1')).rejects.toThrow();
    expect(fetchMock.mock.calls[1][0]).toBe('/api/v1/catalog/packages/p1');
  });
});
