import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { describe, expect, it, vi } from 'vitest';
import { PackageEdit, toCents, toMoney } from './PackageEdit';
import type { ApiResult, PackageDetail, PackagesApi } from './PackagesAdmin';

const ok = <T,>(value: T): Promise<ApiResult<T>> => Promise.resolve({ kind: 'ok', value });

const detail = (over: Partial<PackageDetail> = {}): PackageDetail => ({
  id: 'p1', name: 'Fall Glow', collection: 'Fall', seasonWindowId: 's1', defaultRooms: 3, maxRooms: 8, status: 'DRAFT', version: 1,
  description: 'd', imageUrl: 'u', imageAlt: 'alt', parts: [], prices: [], ...over,
});

function api(over: Partial<PackagesApi> = {}, d: PackageDetail = detail()): PackagesApi {
  return {
    list: vi.fn(),
    seasons: vi.fn(() => ok([{ id: 's1', collection: 'Fall', year: 2026, bookingOpens: '2026-08-15', bookingCloses: '2026-11-15', serviceStart: '2026-09-01', serviceEnd: '2026-12-01' }])),
    retire: vi.fn(() => ok({ ...d, status: 'RETIRED' as const, version: 9 })),
    get: vi.fn(() => ok(d)),
    create: vi.fn(() => ok(d)),
    update: vi.fn(() => ok(d)),
    savePart: vi.fn(() => ok({ ...d, version: 3 })),
    savePrices: vi.fn(() => ok({ ...d, version: 4 })),
    publish: vi.fn(() => ok({ ...d, status: 'PUBLISHED' as const, version: 5 })),
    tiers: vi.fn(() => ok([{ id: 't1', code: 'ESSENTIAL', name: 'Essential' }, { id: 't2', code: 'PREMIUM', name: 'Premium' }])),
    items: vi.fn(() => ok([{ id: 'i1', name: 'Wreath' }])),
    roomTypes: vi.fn(() => ok([{ id: 'r1', name: 'Living room' }])),
    areas: vi.fn(() => ok([{ id: 'a1', name: 'Porch' }])),
    addOns: vi.fn(() => ok([])),
    ...over,
  };
}

const renderIt = (a: PackagesApi, path = '/admin/packages/p1') =>
  render(
    <MemoryRouter initialEntries={[path]}>
      <Routes>
        <Route path="/admin/packages/new" element={<PackageEdit api={a} />} />
        <Route path="/admin/packages/:id" element={<PackageEdit api={a} />} />
      </Routes>
    </MemoryRouter>,
  );

describe('PackageEdit (SCR-054)', () => {
  it('shouldConvertDollarsAndCents', () => {
    expect(toCents('12.34')).toBe(1234);
    expect(toMoney(1234)).toBe('12.34');
    expect(toMoney(null)).toBe('');
  });

  it('shouldLoadExistingPackage', async () => {
    renderIt(api());
    expect(await screen.findByRole('heading', { name: 'Edit package: Fall Glow' })).toBeInTheDocument();
    expect(screen.getByLabelText('Default rooms included (N)')).toHaveValue(3);
    expect(screen.getByRole('button', { name: 'Save' })).toBeInTheDocument();
  });

  it('shouldShowNotFound', async () => {
    renderIt(api({ get: () => Promise.resolve({ kind: 'notfound' }) }));
    expect(await screen.findByRole('alert')).toHaveTextContent('no longer exists');
  });

  it('shouldShowForbidden', async () => {
    renderIt(api({ tiers: () => Promise.resolve({ kind: 'forbidden' }) }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Central Admin');
  });

  it('shouldCreateNewPackageWithPricesItemsAndOptionalArea', async () => {
    const a = api();
    const u = userEvent.setup();
    renderIt(a, '/admin/packages/new');
    expect(await screen.findByRole('heading', { name: 'New package' })).toBeInTheDocument();
    await u.type(screen.getByLabelText('Name'), 'Fall Glow');
    await u.type(screen.getByLabelText('Image alt text'), 'alt');
    await u.type(screen.getByLabelText('Interior Essential price'), '299.00');
    await u.type(screen.getByLabelText('Extra room Essential price'), '40');
    await u.type(screen.getByLabelText('Exterior Premium price'), '500');

    await u.selectOptions(screen.getByLabelText('Room type to add'), 'r1');
    await u.selectOptions(screen.getByLabelText('Item to add (interior)'), 'i1');
    await u.click(screen.getByRole('button', { name: 'Add interior item' }));
    await u.clear(screen.getByLabelText('Living room Wreath Premium quantity'));
    await u.type(screen.getByLabelText('Living room Wreath Premium quantity'), '4');

    await u.selectOptions(screen.getByLabelText('Area to add'), 'a1');
    await u.selectOptions(screen.getByLabelText('Item to add (exterior)'), 'i1');
    await u.click(screen.getByRole('button', { name: 'Add exterior item' }));
    await u.click(screen.getByLabelText('Porch is optional'));
    await u.type(screen.getByLabelText('Porch optional price'), '75');

    await u.click(screen.getByRole('button', { name: 'Save' }));
    expect(await screen.findByRole('status')).toHaveTextContent('Saved as version 4');
    expect(a.create).toHaveBeenCalledWith(expect.objectContaining({ name: 'Fall Glow', defaultRooms: 3, maxRooms: 8 }));
    expect(a.savePart).toHaveBeenCalledWith('p1', 'INTERIOR', [
      { roomTypeId: 'r1', optional: false, optionalPrice: null, items: [{ catalogItemId: 'i1', perTier: [
        { tierId: 't1', quantity: 1, qualityNote: '' }, { tierId: 't2', quantity: 4, qualityNote: '' }] }] },
    ]);
    expect(a.savePart).toHaveBeenCalledWith('p1', 'EXTERIOR', [
      expect.objectContaining({ areaId: 'a1', optional: true, optionalPrice: 7500 }),
    ]);
    expect(a.savePrices).toHaveBeenCalledWith('p1', [
      { part: 'INTERIOR', tierId: 't1', basePrice: 29900, extraRoomPrice: 4000 },
      { part: 'EXTERIOR', tierId: 't2', basePrice: 50000 },
    ]);
    expect(a.publish).not.toHaveBeenCalled();
  });

  it('shouldRequireNameClientSide', async () => {
    const a = api();
    renderIt(a, '/admin/packages/new');
    await userEvent.click(await screen.findByRole('button', { name: 'Save' }));
    expect(await screen.findByText('Name is required.')).toBeInTheDocument();
    expect(a.create).not.toHaveBeenCalled();
  });

  it('shouldRejectAnOptionalAreaWithoutPrice', async () => {
    const u = userEvent.setup();
    renderIt(api(), '/admin/packages/new');
    await u.type(await screen.findByLabelText('Name'), 'X');
    await u.selectOptions(screen.getByLabelText('Area to add'), 'a1');
    await u.selectOptions(screen.getByLabelText('Item to add (exterior)'), 'i1');
    await u.click(screen.getByRole('button', { name: 'Add exterior item' }));
    await u.click(screen.getByLabelText('Porch is optional'));
    await u.click(screen.getByRole('button', { name: 'Save' }));
    expect(await screen.findByText('An optional area needs a price greater than zero.')).toBeInTheDocument();
  });

  it('shouldNeedARoomTypeAndItemToAddARow', async () => {
    const u = userEvent.setup();
    renderIt(api());
    await u.click(await screen.findByRole('button', { name: 'Add interior item' }));
    expect(await screen.findByText('Choose a room type and an item.')).toBeInTheDocument();
  });

  it('shouldPublishAndShowSaveAndPublishLabel', async () => {
    const a = api();
    const u = userEvent.setup();
    renderIt(a);
    await u.selectOptions(await screen.findByLabelText('Status'), 'PUBLISHED');
    await u.click(screen.getByRole('button', { name: 'Save and publish' }));
    expect(await screen.findByRole('status')).toHaveTextContent('Saved as version 5');
    expect(a.publish).toHaveBeenCalledWith('p1');
  });

  it('shouldListMissingPartsWhenPublishIsIncomplete', async () => {
    const a = api({ publish: () => Promise.resolve({ kind: 'incomplete', missing: ['Interior: items for Premium', 'Image alt text'] }) });
    const u = userEvent.setup();
    renderIt(a);
    await u.selectOptions(await screen.findByLabelText('Status'), 'PUBLISHED');
    await u.click(screen.getByRole('button', { name: 'Save and publish' }));
    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Cannot publish.');
    expect(alert).toHaveTextContent('Interior: items for Premium');
    expect(alert).toHaveTextContent('Image alt text');
  });

  it('shouldShowServerFieldErrors', async () => {
    const a = api({ update: () => Promise.resolve({ kind: 'invalid', errors: { maxRooms: 'Maximum rooms must be at least the default rooms.' } }) });
    renderIt(a);
    await userEvent.click(await screen.findByRole('button', { name: 'Save' }));
    expect(await screen.findAllByText('Maximum rooms must be at least the default rooms.')).not.toHaveLength(0);
    expect(screen.getByLabelText('Maximum rooms')).toHaveAttribute('aria-invalid', 'true');
  });

  it('shouldRetireAPublishedPackageViaStatus', async () => {
    const d = detail({ status: 'PUBLISHED' });
    const a = api({}, d);
    const u = userEvent.setup();
    renderIt(a);
    await u.selectOptions(await screen.findByLabelText('Status'), 'RETIRED');
    await u.click(screen.getByRole('button', { name: 'Save' }));
    await waitFor(() => expect(a.retire).toHaveBeenCalledWith('p1'));
    expect(await screen.findByRole('status')).toHaveTextContent('Saved as version 9');
  });

  it('shouldSendOnlyChangedPrices', async () => {
    const d = detail({ prices: [{ part: 'INTERIOR', tierId: 't1', basePrice: 10000, extraRoomPrice: 2000, effectiveFrom: '2026-01-01', version: 1 }] });
    const a = api({}, d);
    const u = userEvent.setup();
    renderIt(a);
    const input = await screen.findByLabelText('Interior Essential price');
    expect(input).toHaveValue('100.00');
    await u.click(screen.getByRole('button', { name: 'Save' }));
    await screen.findByRole('status');
    expect(a.savePrices).not.toHaveBeenCalled();
    await u.clear(input);
    await u.type(input, '120');
    await u.click(screen.getByRole('button', { name: 'Save' }));
    await waitFor(() => expect(a.savePrices).toHaveBeenCalledWith('p1', [{ part: 'INTERIOR', tierId: 't1', basePrice: 12000, extraRoomPrice: 2000 }]));
  });
});
