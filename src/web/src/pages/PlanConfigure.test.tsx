import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { PackageDetailData } from './PackageDetail';
import { PlanConfigure, defaultPlanConfigureApi, draftFrom, priceOf, toBody, type ConfigContext, type PlanConfigureApi } from './PlanConfigure';
import { UnauthorizedError } from './Profile';

const detail: PackageDetailData = {
  id: 'p1', name: 'Fall Cozy Home', collection: 'Fall', description: null, imageUrl: null, altText: null,
  defaultRooms: 3, maxRooms: 5, configVersion: 1,
  tiers: [
    { id: 't1', code: 'ESSENTIAL', name: 'Essential', description: null, qualityRules: null },
    { id: 't2', code: 'SIGNATURE', name: 'Signature', description: null, qualityRules: null },
    { id: 't3', code: 'PREMIUM', name: 'Premium', description: null, qualityRules: null },
  ],
  parts: [
    {
      kind: 'INTERIOR',
      scopes: ['Living room', 'Dining room', 'Bedroom'].map((name, i) => ({ refId: `r${i}`, name, optional: false, optionalPrice: null, items: [] })),
      prices: [
        { tierId: 't1', basePrice: 39000, extraRoomPrice: 9500 },
        { tierId: 't2', basePrice: 56000, extraRoomPrice: 13000 },
        { tierId: 't3', basePrice: 78000, extraRoomPrice: 18000 },
      ],
    },
    {
      kind: 'EXTERIOR',
      scopes: [
        { refId: 'a0', name: 'Entryway', optional: false, optionalPrice: null, items: [{ catalogItemId: 'i1', name: 'Wreath', unit: 'each', perTier: [] }] },
        { refId: 'a1', name: 'Porch', optional: false, optionalPrice: null, items: [] },
        { refId: 'a2', name: 'Yard', optional: true, optionalPrice: 7000, items: [] },
      ],
      prices: [
        { tierId: 't1', basePrice: 29000, extraRoomPrice: null },
        { tierId: 't2', basePrice: 43000, extraRoomPrice: null },
        { tierId: 't3', basePrice: 62000, extraRoomPrice: null },
      ],
    },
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
    <MemoryRouter initialEntries={['/plan-builder/line-1/configure']}>
      <Routes>
        <Route path="/plan-builder/:lineId/configure" element={<PlanConfigure api={a} />} />
        <Route path="/plan-builder/:lineId/rooms" element={<h1>Rooms page</h1>} />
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
afterEach(() => {
  vi.unstubAllGlobals();
  sessionStorage.clear();
});

describe('PlanConfigure', () => {
  it('shows the loading state, then both parts with the default room count and total', async () => {
    setup(api());

    expect(screen.getByRole('region', { name: 'Configure package: loading state' })).toBeInTheDocument();
    expect(await screen.findByRole('heading', { name: 'Configure: Fall Cozy Home, Fall 2026' })).toBeInTheDocument();
    expect(screen.getByRole('radio', { name: 'Interior and exterior' })).toBeChecked();
    expect(screen.getByLabelText('Rooms to decorate')).toHaveTextContent('3');
    expect(screen.getByText(/Includes/)).toHaveTextContent('Includes 3 rooms');
    const live = screen.getByRole('complementary', { name: 'Live price' });
    expect(within(live).getByText('$990.00')).toBeInTheDocument(); // 560 + 430 at Signature
  });

  it('AC-035: choosing exterior only removes the interior part and its price', async () => {
    setup(api());
    await screen.findByRole('heading', { level: 1 });

    await userEvent.click(screen.getByRole('radio', { name: 'Exterior only' }));

    expect(screen.queryByText('Interior rooms')).not.toBeInTheDocument();
    const live = screen.getByRole('complementary', { name: 'Live price' });
    expect(within(live).getByText('$430.00', { selector: '.price' })).toBeInTheDocument();
    expect(within(live).queryByText(/Interior part/)).not.toBeInTheDocument();
  });

  it('AC-035: choosing interior only hides the exterior areas', async () => {
    setup(api());
    await screen.findByRole('heading', { level: 1 });

    await userEvent.click(screen.getByRole('radio', { name: 'Interior only' }));

    expect(screen.queryByText('Exterior areas')).not.toBeInTheDocument();
    expect(within(screen.getByRole('complementary', { name: 'Live price' })).getByText('$560.00', { selector: '.price' })).toBeInTheDocument();
  });

  it('AC-035: shows the validation state when the server says no part is chosen', async () => {
    const a = api({ save: vi.fn(() => Promise.resolve({ status: 'rejected' as const, code: 'PART_REQUIRED', message: 'x' })) });
    setup(a);
    await userEvent.click(await screen.findByRole('button', { name: 'Save and choose room types' }));

    expect(await screen.findByRole('region', { name: 'Configure package: validation state' })).toBeInTheDocument();
    expect(screen.getByRole('alert')).toHaveTextContent('Choose at least one part.');
    expect(screen.getByRole('group', { name: 'What should we decorate?' })).toHaveAttribute('aria-invalid', 'true');

    await userEvent.click(screen.getByRole('radio', { name: 'Exterior only' }));
    expect(screen.getByRole('region', { name: 'Configure package: default state' })).toBeInTheDocument();
  });

  it('AC-036: asks to preselect N and saves the default room types for the interior', async () => {
    const a = api();
    setup(a);
    await userEvent.click(await screen.findByRole('button', { name: 'Save and choose room types' }));

    expect(a.save).toHaveBeenCalledWith('plan-1', 'line-1', {
      scope: 'BOTH', tierId: 't2', rooms: 3, roomTypeIds: ['r0', 'r1', 'r2'], areaIds: [],
    });
    expect(await screen.findByRole('heading', { name: 'Rooms page' })).toBeInTheDocument();
  });

  it('AC-037: each room above N adds the extra-room price of the chosen tier', async () => {
    setup(api());
    await screen.findByRole('heading', { level: 1 });

    await userEvent.click(screen.getByRole('button', { name: 'More rooms' }));
    await userEvent.click(screen.getByRole('button', { name: 'More rooms' }));

    expect(screen.getByLabelText('Rooms to decorate')).toHaveTextContent('5');
    const live = screen.getByRole('complementary', { name: 'Live price' });
    expect(within(live).getByText('$260.00')).toBeInTheDocument(); // 2 x $130.00
    expect(within(live).getByText('$1,250.00')).toBeInTheDocument();

    await userEvent.click(screen.getByRole('radio', { name: 'Premium' }));
    expect(within(live).getByText('$360.00')).toBeInTheDocument(); // 2 x $180.00
  });

  it('AC-037: stops at the maximum with an error and a custom quote link', async () => {
    setup(api());
    await screen.findByRole('heading', { level: 1 });
    for (let i = 0; i < 3; i++) await userEvent.click(screen.getByRole('button', { name: 'More rooms' }));

    expect(screen.getByLabelText('Rooms to decorate')).toHaveTextContent('5');
    expect(screen.getByRole('alert')).toHaveTextContent('Maximum is 5 rooms for this package.');
  });

  it('AC-038: keeps N and explains that the included rooms do not lower the price', async () => {
    setup(api());
    await screen.findByRole('heading', { level: 1 });

    await userEvent.click(screen.getByRole('button', { name: 'Fewer rooms' }));

    expect(screen.getByLabelText('Rooms to decorate')).toHaveTextContent('3');
    expect(screen.getByText(/3 rooms are included in the price, so the price does not decrease/)).toBeInTheDocument();
  });

  it('AC-039: lists included areas with items, adds optional areas at their price and saves the chosen areas', async () => {
    const a = api();
    setup(a);
    await screen.findByRole('heading', { level: 1 });

    const entry = screen.getByRole('checkbox', { name: /Entryway \(Wreath\)/ });
    expect(entry).toBeChecked();
    expect(entry).toBeDisabled();
    expect(screen.getByText('+ $70.00')).toBeInTheDocument();
    const yard = screen.getByRole('checkbox', { name: /Yard/ });
    expect(yard).not.toBeChecked();

    await userEvent.click(yard);
    expect(within(screen.getByRole('complementary', { name: 'Live price' })).getByText('$1,060.00')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Save and choose room types' }));

    expect(a.save).toHaveBeenCalledWith('plan-1', 'line-1', expect.objectContaining({ areaIds: ['a2'] }));
  });

  it('restores a saved exterior-only configuration and saves back to the plan builder', async () => {
    const a = api({}, { scope: 'EXTERIOR', tierId: 't3', rooms: null, roomTypeIds: [], areaIds: ['a0', 'a1', 'a2'] });
    setup(a);

    expect(await screen.findByRole('radio', { name: 'Exterior only' })).toBeChecked();
    expect(screen.getByRole('radio', { name: 'Premium' })).toBeChecked();
    expect(screen.getByRole('checkbox', { name: /Yard/ })).toBeChecked();
    await userEvent.click(screen.getByRole('button', { name: 'Save configuration' }));

    expect(await screen.findByRole('heading', { name: 'Plan builder page' })).toBeInTheDocument();
  });

  it('shows the server message when a rule rejects the save', async () => {
    const a = api({ save: vi.fn(() => Promise.resolve({ status: 'rejected' as const, code: 'PACKAGE_NOT_AVAILABLE', message: 'Package is gone.' })) });
    setup(a);

    await userEvent.click(await screen.findByRole('button', { name: 'Save and choose room types' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('Package is gone.');
  });

  it('shows field errors for areas', async () => {
    const a = api({ save: vi.fn(() => Promise.resolve({ status: 'invalid' as const, errors: { areaIds: 'Choose areas offered by this package.' } })) });
    setup(a);

    await userEvent.click(await screen.findByRole('button', { name: 'Save and choose room types' }));

    expect(await screen.findByText('Choose areas offered by this package.')).toBeInTheDocument();
  });

  it('shows an error with retry when loading fails, then recovers', async () => {
    const load = vi.fn().mockRejectedValueOnce(new Error('boom')).mockResolvedValue({ line, detail, configuration: null });
    setup(api({ load }));

    expect(await screen.findByText(/We could not load this plan line/)).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }));

    expect(await screen.findByRole('heading', { name: /Configure: Fall Cozy Home/ })).toBeInTheDocument();
  });

  it('shows an error when the line or package is not found', async () => {
    setup(api({ load: vi.fn(() => Promise.resolve(null)) }));

    expect(await screen.findByText(/We could not load this plan line/)).toBeInTheDocument();
  });

  it('redirects to sign in without a session or when the API answers 401', async () => {
    setup(api({ load: vi.fn(() => Promise.reject(new UnauthorizedError())) }));
    expect(await screen.findByRole('heading', { name: 'Sign in page' })).toBeInTheDocument();
  });

  it('redirects to sign in when there is no session', () => {
    sessionStorage.clear();
    setup(api());
    expect(screen.getByRole('heading', { name: 'Sign in page' })).toBeInTheDocument();
  });

  it('redirects to sign in when saving answers 401', async () => {
    setup(api({ save: vi.fn(() => Promise.reject(new UnauthorizedError())) }));
    await userEvent.click(await screen.findByRole('button', { name: 'Save and choose room types' }));
    expect(await screen.findByRole('heading', { name: 'Sign in page' })).toBeInTheDocument();
  });

  it('shows a generic error when saving fails unexpectedly', async () => {
    setup(api({ save: vi.fn(() => Promise.reject(new Error('x'))) }));
    await userEvent.click(await screen.findByRole('button', { name: 'Save and choose room types' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Something went wrong.');
  });
});

describe('configuration helpers', () => {
  const ctx = { line, detail, configuration: null };

  it('draftFrom preselects N rooms, both parts and the middle tier', () => {
    const d = draftFrom(ctx);
    expect(d).toMatchObject({ part: 'both', rooms: 3, tierId: 't2', optionalAreaIds: [] });
    expect(d.roomTypeIds).toEqual(['r0', 'r1', 'r2']);
  });

  it('toBody drops the data of an unselected part', () => {
    expect(toBody({ ...draftFrom(ctx), part: 'ext', optionalAreaIds: ['a2'] })).toMatchObject({ scope: 'EXTERIOR', rooms: null, roomTypeIds: [], areaIds: ['a2'] });
    expect(toBody({ ...draftFrom(ctx), part: 'int', optionalAreaIds: ['a2'] })).toMatchObject({ scope: 'INTERIOR', rooms: 3, areaIds: [] });
    expect(toBody({ ...draftFrom(ctx), part: '' }).scope).toBe('');
  });

  it('priceOf never goes below the included price and sums parts', () => {
    const d = draftFrom(ctx);
    expect(priceOf(detail, { ...d, rooms: 2 }).extraRooms).toBe(0);
    expect(priceOf(detail, { ...d, rooms: 4 }).total).toBe(56000 + 13000 + 43000);
    expect(priceOf(detail, { ...d, part: '' }).total).toBe(0);
  });
});

describe('defaultPlanConfigureApi', () => {
  it('saves with PUT and maps 400, 422 and 401', async () => {
    const body = { scope: 'BOTH' as const, tierId: 't2', rooms: 3, roomTypeIds: ['r0', 'r1', 'r2'], areaIds: [] };
    const fetchMock = vi.fn()
      .mockResolvedValueOnce({ ok: true, status: 200, json: () => Promise.resolve({}) })
      .mockResolvedValueOnce({ ok: false, status: 400, json: () => Promise.resolve({ errors: { roomTypeIds: 'bad' } }) })
      .mockResolvedValueOnce({ ok: false, status: 422, json: () => Promise.resolve({ code: 'ROOMS_ABOVE_MAX', message: 'Max' }) })
      .mockResolvedValueOnce({ ok: false, status: 401, json: () => Promise.resolve({}) })
      .mockResolvedValueOnce({ ok: false, status: 500, json: () => Promise.resolve({}) });
    vi.stubGlobal('fetch', fetchMock);

    expect(await defaultPlanConfigureApi.save('plan-1', 'line-1', body)).toEqual({ status: 'ok' });
    expect(fetchMock.mock.calls[0][0]).toBe('/api/v1/me/plans/plan-1/lines/line-1/configuration');
    expect(fetchMock.mock.calls[0][1].method).toBe('PUT');
    expect(await defaultPlanConfigureApi.save('plan-1', 'line-1', body)).toEqual({ status: 'invalid', errors: { roomTypeIds: 'bad' } });
    expect(await defaultPlanConfigureApi.save('plan-1', 'line-1', body)).toEqual({ status: 'rejected', code: 'ROOMS_ABOVE_MAX', message: 'Max' });
    await expect(defaultPlanConfigureApi.save('plan-1', 'line-1', body)).rejects.toBeInstanceOf(UnauthorizedError);
    await expect(defaultPlanConfigureApi.save('plan-1', 'line-1', body)).rejects.toThrow();
  });

  it('loads the line, package and stored configuration', async () => {
    const fetchMock = vi.fn((url: string) => {
      if (url.includes('/lines/line-1/configuration')) return Promise.resolve({ ok: true, status: 200, json: () => Promise.resolve({ configuration: null }) });
      if (url.includes('/catalog/packages/p1')) return Promise.resolve({ ok: true, status: 200, json: () => Promise.resolve(detail) });
      return Promise.resolve({ ok: true, status: 200, json: () => Promise.resolve({ lines: [line] }) });
    });
    vi.stubGlobal('fetch', fetchMock);

    const ctx = await defaultPlanConfigureApi.load('plan-1', 'line-1');
    expect(ctx?.line.id).toBe('line-1');
    expect(ctx?.detail.name).toBe('Fall Cozy Home');
    expect(ctx?.configuration).toBeNull();
    await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(3));
  });

  it('returns null for an unknown line', async () => {
    vi.stubGlobal('fetch', vi.fn(() => Promise.resolve({ ok: true, status: 200, json: () => Promise.resolve({ lines: [] }) })));
    expect(await defaultPlanConfigureApi.load('plan-1', 'nope')).toBeNull();
  });
});
