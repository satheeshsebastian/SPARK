import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { PackageDetailData } from './PackageDetail';
import type { ConfigContext, PlanConfigureApi } from './PlanConfigure';
import { PlanRooms } from './PlanRooms';
import { UnauthorizedError } from './Profile';

const detail: PackageDetailData = {
  id: 'p1', name: 'Fall Cozy Home', collection: 'Fall', description: null, imageUrl: null, altText: null,
  defaultRooms: 3, maxRooms: 4, configVersion: 1,
  tiers: [
    { id: 't1', code: 'ESSENTIAL', name: 'Essential', description: null, qualityRules: null },
    { id: 't2', code: 'SIGNATURE', name: 'Signature', description: null, qualityRules: null },
  ],
  parts: [
    {
      kind: 'INTERIOR',
      scopes: ['Living room', 'Dining room', 'Bedroom'].map((name, i) => ({ refId: `r${i}`, name, optional: false, optionalPrice: null, items: [] })),
      prices: [
        { tierId: 't1', basePrice: 39000, extraRoomPrice: 9500 },
        { tierId: 't2', basePrice: 56000, extraRoomPrice: 13000 },
      ],
    },
    { kind: 'EXTERIOR', scopes: [], prices: [{ tierId: 't2', basePrice: 43000, extraRoomPrice: null }] },
  ],
  addOns: [], restrictions: [],
};
const line = { id: 'line-1', homeId: 'h1', season: 'Fall', year: 2026, packageId: 'p1', packageName: 'Fall Cozy Home' };

function api(over: Partial<PlanConfigureApi> = {}, configuration: ConfigContext['configuration'] = null): PlanConfigureApi {
  return {
    load: vi.fn(() => Promise.resolve({ line, detail, configuration })),
    save: vi.fn(() => Promise.resolve({ status: 'ok' as const })),
    ...over,
  };
}

function setup(a: PlanConfigureApi) {
  render(
    <MemoryRouter initialEntries={['/plan-builder/line-1/rooms']}>
      <Routes>
        <Route path="/plan-builder/:lineId/rooms" element={<PlanRooms api={a} />} />
        <Route path="/plan-builder/:lineId/configure" element={<h1>Configure page</h1>} />
        <Route path="/plan-builder" element={<h1>Plan builder page</h1>} />
        <Route path="/signin" element={<h1>Sign in page</h1>} />
      </Routes>
    </MemoryRouter>,
  );
}

beforeEach(() => {
  sessionStorage.setItem('spark.session', JSON.stringify({ accessToken: 'a', refreshToken: 'r-token' }));
  sessionStorage.setItem('spark.planId', 'plan-1');
});
afterEach(() => sessionStorage.clear());

describe('PlanRooms', () => {
  it('AC-036: preselects the default room count with a room type per room, all included', async () => {
    setup(api());

    expect(screen.getByRole('region', { name: 'Rooms: loading state' })).toBeInTheDocument();
    expect(await screen.findByRole('heading', { name: 'Rooms: count and types' })).toBeInTheDocument();
    expect(screen.getByLabelText('Rooms to decorate')).toHaveTextContent('3');
    expect(screen.getByLabelText('Room 1')).toHaveValue('r0');
    expect(screen.getByLabelText('Room 3')).toHaveValue('r2');
    expect(screen.getAllByText('included')).toHaveLength(3);
    expect(within(screen.getByRole('complementary', { name: 'Live price' })).getByText('$560.00', { selector: 'dd' })).toBeInTheDocument();
  });

  it('AC-037: adding a room adds an extra room row at the extra-room price and updates the breakdown', async () => {
    const a = api();
    setup(a);
    await screen.findByRole('heading', { level: 1 });

    await userEvent.click(screen.getByRole('button', { name: 'More rooms' }));

    expect(screen.getByLabelText('Room 4 (extra)')).toBeInTheDocument();
    expect(screen.getByText('+ $130.00', { selector: '.tag' })).toBeInTheDocument();
    const live = screen.getByRole('complementary', { name: 'Live price' });
    expect(within(live).getByText('Interior part (3 rooms included)')).toBeInTheDocument();
    expect(within(live).getByText('Extra rooms (1)')).toBeInTheDocument();
    expect(within(live).getByText('$130.00', { selector: 'dd' })).toBeInTheDocument();

    await userEvent.selectOptions(screen.getByLabelText('Room 4 (extra)'), 'r1');
    await userEvent.click(screen.getByRole('button', { name: 'Save rooms' }));
    expect(a.save).toHaveBeenCalledWith('plan-1', 'line-1', expect.objectContaining({ rooms: 4, roomTypeIds: ['r0', 'r1', 'r2', 'r1'] }));
    expect(await screen.findByRole('heading', { name: 'Plan builder page' })).toBeInTheDocument();
  });

  it('AC-037: shows the error state at the maximum with a custom quote link, keeping the count', async () => {
    setup(api());
    await screen.findByRole('heading', { level: 1 });
    await userEvent.click(screen.getByRole('button', { name: 'More rooms' }));
    await userEvent.click(screen.getByRole('button', { name: 'More rooms' }));

    expect(screen.getByRole('region', { name: 'Rooms: error state' })).toBeInTheDocument();
    expect(screen.getByRole('alert')).toHaveTextContent('Maximum is 4 rooms for this package.');
    expect(screen.getByRole('link', { name: 'Custom quote' })).toBeInTheDocument();
    expect(screen.getByLabelText('Rooms to decorate')).toHaveTextContent('4');
  });

  it('AC-038: keeps N when lowering and explains the price does not decrease', async () => {
    setup(api());
    await screen.findByRole('heading', { level: 1 });

    await userEvent.click(screen.getByRole('button', { name: 'Fewer rooms' }));

    expect(screen.getByLabelText('Rooms to decorate')).toHaveTextContent('3');
    expect(screen.getByText(/3 rooms are included in the price, so the price does not decrease/)).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Custom quote' })).not.toBeInTheDocument();
  });

  it('AC-038: removing an added room returns to N without lowering below it', async () => {
    setup(api());
    await screen.findByRole('heading', { level: 1 });
    await userEvent.click(screen.getByRole('button', { name: 'More rooms' }));
    await userEvent.click(screen.getByRole('button', { name: 'Fewer rooms' }));

    expect(screen.getByLabelText('Rooms to decorate')).toHaveTextContent('3');
    expect(screen.queryByLabelText('Room 4 (extra)')).not.toBeInTheDocument();
  });

  it('changing the tier updates the extra-room price', async () => {
    setup(api());
    await screen.findByRole('heading', { level: 1 });

    await userEvent.click(screen.getByRole('radio', { name: 'Essential' }));

    expect(screen.getByText(/\$95\.00/)).toBeInTheDocument();
  });

  it('restores saved room types', async () => {
    setup(api({}, { scope: 'INTERIOR', tierId: 't2', rooms: 3, roomTypeIds: ['r2', 'r2', 'r0'], areaIds: [] }));

    expect(await screen.findByLabelText('Room 1')).toHaveValue('r2');
    expect(screen.getByLabelText('Room 3')).toHaveValue('r0');
  });

  it('says there are no rooms to choose when interior is not part of the configuration', async () => {
    setup(api({}, { scope: 'EXTERIOR', tierId: 't2', rooms: null, roomTypeIds: [], areaIds: [] }));

    expect(await screen.findByText(/no rooms to choose/)).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Change parts' })).toHaveAttribute('href', '/plan-builder/line-1/configure');
  });

  it('shows the field error for room types and a server rejection message', async () => {
    const save = vi.fn()
      .mockResolvedValueOnce({ status: 'invalid', errors: { roomTypeIds: 'Choose room types offered by this package.' } })
      .mockResolvedValueOnce({ status: 'rejected', code: 'ROOMS_ABOVE_MAX', message: 'Maximum is 4 rooms for this package.' });
    setup(api({ save }));
    await userEvent.click(await screen.findByRole('button', { name: 'Save rooms' }));
    expect(await screen.findByText('Choose room types offered by this package.')).toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Save rooms' }));
    expect(await screen.findByRole('region', { name: 'Rooms: error state' })).toBeInTheDocument();
  });

  it('shows an error with retry when loading fails', async () => {
    setup(api({ load: vi.fn().mockRejectedValueOnce(new Error('x')).mockResolvedValue({ line, detail, configuration: null }) }));

    expect(await screen.findByText(/We could not load this plan line/)).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }));
    expect(await screen.findByRole('heading', { name: 'Rooms: count and types' })).toBeInTheDocument();
  });

  it('redirects to sign in on 401', async () => {
    setup(api({ load: vi.fn(() => Promise.reject(new UnauthorizedError())) }));
    expect(await screen.findByRole('heading', { name: 'Sign in page' })).toBeInTheDocument();
  });
});
