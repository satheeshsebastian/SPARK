import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import type { PackageDetailData } from '../pages/PackageDetail';
import { TierComparison, itemRows } from './TierComparison';

const detail: PackageDetailData = {
  id: 'p1', name: 'Fall Cozy Home', collection: 'Fall', description: null, imageUrl: null, altText: null,
  defaultRooms: 3, maxRooms: 4, configVersion: 1,
  tiers: [
    { id: 't1', code: 'ESSENTIAL', name: 'Essential', description: 'Core items, standard quality', qualityRules: null },
    { id: 't2', code: 'SIGNATURE', name: 'Signature', description: 'More items', qualityRules: 'Upgraded materials' },
    { id: 't3', code: 'PREMIUM', name: 'Premium', description: null, qualityRules: null },
  ],
  parts: [
    {
      kind: 'INTERIOR',
      scopes: [{
        refId: 'r1', name: 'Living room', optional: false, optionalPrice: null,
        items: [{
          catalogItemId: 'i1', name: 'Accent pillows', unit: 'each',
          perTier: [{ tierId: 't1', quantity: 2, qualityNote: null }, { tierId: 't2', quantity: 4, qualityNote: 'Velvet covers' }],
        }],
      }],
      prices: [
        { tierId: 't1', basePrice: 39000, extraRoomPrice: 9500 },
        { tierId: 't2', basePrice: 56000, extraRoomPrice: 13000 },
        { tierId: 't3', basePrice: 78000, extraRoomPrice: 18000 },
      ],
    },
    {
      kind: 'EXTERIOR',
      scopes: [{
        refId: 'a1', name: 'Yard', optional: true, optionalPrice: 7000,
        items: [{ catalogItemId: 'i2', name: 'Yard stakes', unit: '', perTier: [{ tierId: 't3', quantity: 10, qualityNote: null }] }],
      }],
      prices: [{ tierId: 't1', basePrice: 29000, extraRoomPrice: null }],
    },
  ],
  addOns: [], restrictions: [],
};

describe('TierComparison', () => {
  it('AC-040: lists each tier with its prices, extra-room price, description and quality notes', () => {
    render(<TierComparison detail={detail} tierId="t2" onChange={() => {}} />);

    const essential = screen.getByRole('heading', { name: 'Essential' }).closest('.card') as HTMLElement;
    expect(within(essential).getByText(/\$390\.00/)).toBeInTheDocument();
    expect(within(essential).getByText(/\$290\.00/)).toBeInTheDocument();
    expect(within(essential).getByText('Extra room $95.00')).toBeInTheDocument();
    expect(within(essential).getByText('Core items, standard quality')).toBeInTheDocument();
    const signature = screen.getByRole('heading', { name: 'Signature' }).closest('.card') as HTMLElement;
    expect(within(signature).getByText('Upgraded materials')).toBeInTheDocument();
    expect(within(signature).queryByText(/exterior/)).not.toBeInTheDocument();
  });

  it('AC-040: shows item quantities and quality notes per tier, with a dash where a tier has no item', () => {
    render(<TierComparison detail={detail} tierId="t2" onChange={() => {}} />);

    const table = screen.getByRole('table');
    const pillows = within(table).getByRole('row', { name: /Interior: Living room/ });
    expect(within(pillows).getByText('2')).toBeInTheDocument();
    expect(within(pillows).getByText('4')).toBeInTheDocument();
    expect(within(pillows).getByText('Velvet covers')).toBeInTheDocument();
    expect(within(pillows).getByLabelText('not included')).toBeInTheDocument();
    const yard = within(table).getByRole('row', { name: /Exterior: Yard \(optional area\)/ });
    expect(within(yard).getByText('10')).toBeInTheDocument();
    expect(within(table).getAllByRole('columnheader').map((h) => h.textContent)).toEqual(['Part and area', 'Catalog item', 'Essential', 'Signature', 'Premium']);
  });

  it('says so when the package lists no items', () => {
    render(<TierComparison detail={{ ...detail, parts: detail.parts.map((p) => ({ ...p, scopes: [] })) }} tierId="t1" onChange={() => {}} />);

    expect(screen.getByText('No items are listed for this package yet.')).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });

  it('reports the tier choice', async () => {
    const onChange = vi.fn();
    render(<TierComparison detail={detail} tierId="t2" onChange={onChange} />);

    expect(screen.getByRole('radio', { name: 'Signature' })).toBeChecked();
    await userEvent.click(screen.getByRole('radio', { name: 'Premium' }));

    expect(onChange).toHaveBeenCalledWith('t3');
  });

  it('builds one row per item and area', () => {
    expect(itemRows(detail).map((r) => r.item)).toEqual(['Accent pillows', 'Yard stakes']);
  });
});
