import { fireEvent, render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { PackageDetailData } from './PackageDetail';
import { PlanAddOns } from './PlanAddOns';
import type { PlanConfigureApi } from './PlanConfigure';
import type { QuoteApi, QuoteData, QuoteLineBody } from './PlanTiers';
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
      scopes: [{ refId: 'r1', name: 'Living room', optional: false, optionalPrice: null, items: [] }],
      prices: [{ tierId: 't1', basePrice: 39000, extraRoomPrice: 9500 }, { tierId: 't2', basePrice: 56000, extraRoomPrice: 13000 }],
    },
    { kind: 'EXTERIOR', scopes: [], prices: [{ tierId: 't1', basePrice: 29000, extraRoomPrice: null }, { tierId: 't2', basePrice: 43000, extraRoomPrice: null }] },
  ],
  addOns: [
    { id: 'a1', name: 'Extra wreath', price: 4500, maxQuantity: 3 },
    { id: 'a2', name: 'Light timer', price: 2500, maxQuantity: 2 },
  ],
  restrictions: [],
};
const line = { id: 'line-1', homeId: 'h1', season: 'Fall', year: 2026, packageId: 'p1', packageName: 'Fall Cozy Home' };

const money = (minor: number) => ({ amount: minor / 100, minor, currency: 'USD' });
const unit: Record<string, { name: string; price: number }> = { a1: { name: 'Extra wreath', price: 4500 }, a2: { name: 'Light timer', price: 2500 } };

/** The server's answer: Signature interior + exterior ($990.00) plus each add-on as its own line. */
function serverQuote(body: QuoteLineBody): QuoteData {
  const parts: QuoteData['lines'][0]['parts'] = [
    { kind: 'INTERIOR', base: money(56000), includedRooms: 3, extraRooms: 0, extraRoomsTotal: money(0), total: money(56000) },
    { kind: 'EXTERIOR', base: money(43000), total: money(43000) },
  ];
  const addOns = body.addOns.map((a) => ({ addOnId: a.addOnId, name: unit[a.addOnId].name, qty: a.qty, unitPrice: money(unit[a.addOnId].price), total: money(unit[a.addOnId].price * a.qty) }));
  const subtotal = 99000 + addOns.reduce((n, a) => n + a.total.minor, 0);
  return { quoteId: 'q', currency: 'USD', configVersion: 'pv_1', totalDue: money(subtotal), lines: [{ package: 'Fall Cozy Home', tier: 'SIGNATURE', parts, addOns, subtotal: money(subtotal) }] };
}

/** Mimics the server rule: quantity above the add-on maximum is rejected (AC-041). */
function quoteApi(): QuoteApi {
  const max: Record<string, number> = { a1: 3, a2: 2 };
  return {
    quote: vi.fn((b: QuoteLineBody) => {
      const over = b.addOns.find((a) => a.qty > max[a.addOnId]);
      return Promise.resolve(over
        ? { status: 'rejected' as const, code: 'ADDON_ABOVE_MAX', message: `At most ${max[over.addOnId]} of this add-on can be added.` }
        : { status: 'ok' as const, quote: serverQuote(b) });
    }),
  };
}

function api(d: PackageDetailData = detail, over: Partial<PlanConfigureApi> = {}): PlanConfigureApi {
  return {
    load: vi.fn(() => Promise.resolve({ line, detail: d, configuration: null })),
    save: vi.fn(() => Promise.resolve({ status: 'ok' as const })),
    ...over,
  };
}

function setup(a: PlanConfigureApi, q: QuoteApi) {
  render(
    <MemoryRouter initialEntries={['/plan-builder/line-1/addons']}>
      <Routes>
        <Route path="/plan-builder/:lineId/addons" element={<PlanAddOns api={a} quoteApi={q} />} />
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

const live = () => screen.getByRole('complementary', { name: 'Live price' });

describe('PlanAddOns', () => {
  it('lists the add-ons with prices and maximums, none chosen at first', async () => {
    setup(api(), quoteApi());

    expect(screen.getByRole('region', { name: 'Add-ons: loading state' })).toBeInTheDocument();
    expect(await screen.findByRole('heading', { name: 'Add-ons' })).toBeInTheDocument();
    expect(screen.getByRole('checkbox', { name: 'Extra wreath' })).not.toBeChecked();
    expect(screen.getByText('$45.00')).toBeInTheDocument();
    expect(screen.getByText('max 3')).toBeInTheDocument();
    expect(await within(live()).findByText('$990.00', { selector: 'strong' })).toBeInTheDocument();
  });

  it('AC-041: adding an add-on with a quantity prices it as its own line and updates the total', async () => {
    const q = quoteApi();
    setup(api(), q);
    await screen.findByRole('heading', { name: 'Add-ons' });

    await userEvent.click(screen.getByRole('checkbox', { name: 'Extra wreath' }));
    expect(await within(live()).findByText('Add-on: Extra wreath x 1')).toBeInTheDocument();
    const qty = screen.getByLabelText('Quantity of Extra wreath');
    fireEvent.change(qty, { target: { value: '2' } });

    expect(await within(live()).findByText('Add-on: Extra wreath x 2')).toBeInTheDocument();
    expect(within(live()).getByText('$90.00', { selector: 'dd' })).toBeInTheDocument();
    expect(within(live()).getByText('$1,080.00', { selector: 'strong' })).toBeInTheDocument();
    expect(within(live()).getByText('$560.00', { selector: 'dd' })).toBeInTheDocument();
    expect(q.quote).toHaveBeenLastCalledWith(expect.objectContaining({ addOns: [{ addOnId: 'a1', qty: 2 }] }));
    expect(JSON.parse(sessionStorage.getItem('spark.addons.line-1') ?? '{}')).toEqual({ a1: 2 });
  });

  it('AC-041: shows the server rejection above the maximum quantity and blocks continuing', async () => {
    setup(api(), quoteApi());
    await screen.findByRole('heading', { name: 'Add-ons' });
    await userEvent.click(screen.getByRole('checkbox', { name: 'Light timer' }));
    const qty = screen.getByLabelText('Quantity of Light timer');

    fireEvent.change(qty, { target: { value: '3' } });

    expect(await screen.findByText('At most 2 of this add-on can be added.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Review price' })).toBeDisabled();

    fireEvent.change(qty, { target: { value: '2' } });
    expect(await within(live()).findByText('Add-on: Light timer x 2')).toBeInTheDocument();
    expect(screen.queryByText('At most 2 of this add-on can be added.')).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Review price' })).toBeEnabled();
  });

  it('removing an add-on drops its line from the price', async () => {
    setup(api(), quoteApi());
    await screen.findByRole('heading', { name: 'Add-ons' });
    await userEvent.click(screen.getByRole('checkbox', { name: 'Extra wreath' }));
    await within(live()).findByText('Add-on: Extra wreath x 1');

    await userEvent.click(screen.getByRole('checkbox', { name: 'Extra wreath' }));

    expect(await within(live()).findByText('Add-ons')).toBeInTheDocument();
    expect(screen.queryByLabelText('Quantity of Extra wreath')).not.toBeInTheDocument();
    expect(within(live()).getByText('$990.00', { selector: 'strong' })).toBeInTheDocument();
  });

  it('AC-042: changing the tier or the part asks the server for a new price', async () => {
    const q = quoteApi();
    setup(api(), q);
    await screen.findByRole('heading', { name: 'Add-ons' });

    await userEvent.click(screen.getByRole('radio', { name: 'Essential' }));
    await userEvent.click(screen.getByRole('radio', { name: 'Exterior only' }));

    expect(q.quote).toHaveBeenCalledWith(expect.objectContaining({ tierId: 't1', scope: 'BOTH' }));
    expect(q.quote).toHaveBeenLastCalledWith(expect.objectContaining({ tierId: 't1', scope: 'EXTERIOR', rooms: null }));
  });

  it('restores add-ons chosen earlier in the session', async () => {
    sessionStorage.setItem('spark.addons.line-1', JSON.stringify({ a2: 2 }));
    setup(api(), quoteApi());

    expect(await screen.findByRole('checkbox', { name: 'Light timer' })).toBeChecked();
    expect(screen.getByLabelText('Quantity of Light timer')).toHaveValue(2);
  });

  it('saves the configuration and returns to the plan builder', async () => {
    const a = api();
    setup(a, quoteApi());
    await userEvent.click(await screen.findByRole('button', { name: 'Review price' }));

    expect(a.save).toHaveBeenCalledWith('plan-1', 'line-1', expect.objectContaining({ scope: 'BOTH', tierId: 't2' }));
    expect(await screen.findByRole('heading', { name: 'Plan builder page' })).toBeInTheDocument();
  });

  it('shows the empty state when the package has no add-ons', async () => {
    const a = api({ ...detail, addOns: [] });
    setup(a, quoteApi());

    expect(await screen.findByRole('region', { name: 'Add-ons: empty state' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'No add-ons for this package' })).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Continue to price' }));
    expect(a.save).toHaveBeenCalled();
    expect(await screen.findByRole('heading', { name: 'Plan builder page' })).toBeInTheDocument();
  });

  it('redirects to sign in on 401 and offers retry when loading fails', async () => {
    setup(api(detail, { load: vi.fn(() => Promise.reject(new UnauthorizedError())) }), quoteApi());
    expect(await screen.findByRole('heading', { name: 'Sign in page' })).toBeInTheDocument();
  });

  it('shows an error with retry when loading fails', async () => {
    setup(api(detail, { load: vi.fn().mockRejectedValueOnce(new Error('x')).mockResolvedValue({ line, detail, configuration: null }) }), quoteApi());

    expect(await screen.findByText(/We could not load this plan line/)).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }));
    expect(await screen.findByRole('heading', { name: 'Add-ons' })).toBeInTheDocument();
  });
});
