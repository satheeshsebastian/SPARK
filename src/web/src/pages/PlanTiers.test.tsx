import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { PackageDetailData } from './PackageDetail';
import type { ConfigContext, PlanConfigureApi } from './PlanConfigure';
import { PlanTiers, quoteBody, readAddOnPicks, writeAddOnPicks, type QuoteApi, type QuoteData, type QuoteLineBody } from './PlanTiers';
import { UnauthorizedError } from './Profile';

const detail: PackageDetailData = {
  id: 'p1', name: 'Fall Cozy Home', collection: 'Fall', description: null, imageUrl: null, altText: null,
  defaultRooms: 3, maxRooms: 4, configVersion: 1,
  tiers: [
    { id: 't1', code: 'ESSENTIAL', name: 'Essential', description: 'Core items', qualityRules: null },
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
  addOns: [], restrictions: [],
};
const line = { id: 'line-1', homeId: 'h1', season: 'Fall', year: 2026, packageId: 'p1', packageName: 'Fall Cozy Home' };

const money = (minor: number) => ({ amount: minor / 100, minor, currency: 'USD' });

/** What the server would answer for the given body: interior and exterior prices per tier plus add-ons at 45.00. */
function serverQuote(body: QuoteLineBody): QuoteData {
  const t = body.tierId === 't1' ? { i: 39000, e: 29000 } : { i: 56000, e: 43000 };
  const parts: QuoteData['lines'][0]['parts'] = [];
  if (body.scope !== 'EXTERIOR') parts.push({ kind: 'INTERIOR', base: money(t.i), includedRooms: 3, extraRooms: 0, extraRoomsTotal: money(0), total: money(t.i) });
  if (body.scope !== 'INTERIOR') parts.push({ kind: 'EXTERIOR', base: money(t.e), total: money(t.e) });
  const addOns = body.addOns.map((a) => ({ addOnId: a.addOnId, name: 'Extra wreath', qty: a.qty, unitPrice: money(4500), total: money(4500 * a.qty) }));
  const subtotal = parts.reduce((n, p) => n + p.total.minor, 0) + addOns.reduce((n, a) => n + a.total.minor, 0);
  return {
    quoteId: 'q_1', currency: 'USD', configVersion: 'pv_1', totalDue: money(subtotal),
    lines: [{ package: 'Fall Cozy Home', tier: body.tierId === 't1' ? 'ESSENTIAL' : 'SIGNATURE', parts, addOns, subtotal: money(subtotal) }],
  };
}

function quoteApi(over: Partial<QuoteApi> = {}): QuoteApi {
  return { quote: vi.fn((b: QuoteLineBody) => Promise.resolve({ status: 'ok' as const, quote: serverQuote(b) })), ...over };
}

function api(over: Partial<PlanConfigureApi> = {}, configuration: ConfigContext['configuration'] = null): PlanConfigureApi {
  return {
    load: vi.fn(() => Promise.resolve({ line, detail, configuration })),
    save: vi.fn(() => Promise.resolve({ status: 'ok' as const })),
    ...over,
  };
}

function setup(a: PlanConfigureApi, q: QuoteApi) {
  render(
    <MemoryRouter initialEntries={['/plan-builder/line-1/tiers']}>
      <Routes>
        <Route path="/plan-builder/:lineId/tiers" element={<PlanTiers api={a} quoteApi={q} />} />
        <Route path="/plan-builder/:lineId/addons" element={<h1>Add-ons page</h1>} />
        <Route path="/signin" element={<h1>Sign in page</h1>} />
        <Route path="/plan-builder" element={<h1>Plan builder page</h1>} />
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

describe('PlanTiers', () => {
  it('shows the loading state, then the tiers with the server price of the default selection', async () => {
    setup(api(), quoteApi());

    expect(screen.getByRole('region', { name: 'Service tier: loading state' })).toHaveTextContent('Loading tiers...');
    expect(await screen.findByRole('heading', { name: 'Compare service tiers' })).toBeInTheDocument();
    expect(await within(live()).findByText('$990.00', { selector: 'strong' })).toBeInTheDocument();
    expect(within(live()).getByText('Interior part (3 rooms included)')).toBeInTheDocument();
    expect(within(live()).getByText('Add-ons')).toBeInTheDocument();
    expect(screen.getByRole('radio', { name: 'Signature' })).toBeChecked();
    expect(screen.getByRole('heading', { name: 'Essential' })).toBeInTheDocument();
  });

  it('AC-042: changing the tier asks the server again and shows the new itemized price', async () => {
    const q = quoteApi();
    setup(api(), q);
    await within(await screen.findByRole('complementary', { name: 'Live price' })).findByText('$990.00', { selector: 'strong' });

    await userEvent.click(screen.getByRole('radio', { name: 'Essential' }));

    expect(await within(live()).findByText('$680.00', { selector: 'strong' })).toBeInTheDocument();
    expect(within(live()).getByText('$390.00', { selector: 'dd' })).toBeInTheDocument();
    expect(within(live()).getByText('$290.00', { selector: 'dd' })).toBeInTheDocument();
    expect(q.quote).toHaveBeenLastCalledWith(expect.objectContaining({ packageId: 'p1', scope: 'BOTH', tierId: 't1', rooms: 3 }));
  });

  it('AC-042: changing the part drops the other part from the price', async () => {
    const q = quoteApi();
    setup(api(), q);
    await screen.findByRole('heading', { name: 'Compare service tiers' });

    await userEvent.click(screen.getByRole('radio', { name: 'Interior only' }));

    expect(await within(live()).findByText('$560.00', { selector: 'strong' })).toBeInTheDocument();
    expect(within(live()).queryByText('Exterior part')).not.toBeInTheDocument();
    expect(q.quote).toHaveBeenLastCalledWith(expect.objectContaining({ scope: 'INTERIOR', areas: [] }));
  });

  it('AC-041: shows add-ons chosen earlier as their own price line', async () => {
    writeAddOnPicks('line-1', { a1: 2 });
    const q = quoteApi();
    setup(api(), q);

    expect(await within(await screen.findByRole('complementary', { name: 'Live price' })).findByText('Add-on: Extra wreath x 2')).toBeInTheDocument();
    expect(within(live()).getByText('$90.00', { selector: 'dd' })).toBeInTheDocument();
    expect(within(live()).getByText('$1,080.00', { selector: 'strong' })).toBeInTheDocument();
    expect(q.quote).toHaveBeenCalledWith(expect.objectContaining({ addOns: [{ addOnId: 'a1', qty: 2 }] }));
  });

  it('saves the configuration and continues to add-ons', async () => {
    const a = api();
    setup(a, quoteApi());
    await userEvent.click(await screen.findByRole('radio', { name: 'Essential' }));

    await userEvent.click(screen.getByRole('button', { name: 'Continue to add-ons' }));

    expect(a.save).toHaveBeenCalledWith('plan-1', 'line-1', expect.objectContaining({ scope: 'BOTH', tierId: 't1', rooms: 3 }));
    expect(await screen.findByRole('heading', { name: 'Add-ons page' })).toBeInTheDocument();
  });

  it('stays on the page and shows the message when saving is rejected', async () => {
    const save = vi.fn().mockResolvedValue({ status: 'rejected', code: 'PACKAGE_NOT_AVAILABLE', message: 'This package is not available.' });
    setup(api({ save }), quoteApi());

    await userEvent.click(await screen.findByRole('button', { name: 'Continue to add-ons' }));

    expect(await screen.findByText('This package is not available.')).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Compare service tiers' })).toBeInTheDocument();
  });

  it('shows a retryable error when the price cannot be calculated', async () => {
    const q = quoteApi({ quote: vi.fn().mockRejectedValueOnce(new Error('x')).mockImplementation((b: QuoteLineBody) => Promise.resolve({ status: 'ok', quote: serverQuote(b) })) });
    setup(api(), q);

    expect(await screen.findByText('We could not calculate the price.')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }));

    expect(await within(live()).findByText('$990.00', { selector: 'strong' })).toBeInTheDocument();
  });

  it('shows the server message when the selection is rejected and keeps the last price', async () => {
    const quote = vi.fn()
      .mockImplementationOnce((b: QuoteLineBody) => Promise.resolve({ status: 'ok', quote: serverQuote(b) }))
      .mockResolvedValue({ status: 'rejected', code: 'ROOMS_ABOVE_MAX', message: 'Maximum is 4 rooms for this package.' });
    setup(api(), { quote });
    await within(await screen.findByRole('complementary', { name: 'Live price' })).findByText('$990.00', { selector: 'strong' });

    await userEvent.click(screen.getByRole('radio', { name: 'Essential' }));

    expect(await screen.findByText('Maximum is 4 rooms for this package.')).toBeInTheDocument();
    expect(within(live()).getByText('$990.00', { selector: 'strong' })).toBeInTheDocument();
  });

  it('redirects to sign in on 401 from the page or the quote', async () => {
    setup(api({ load: vi.fn(() => Promise.reject(new UnauthorizedError())) }), quoteApi());
    expect(await screen.findByRole('heading', { name: 'Sign in page' })).toBeInTheDocument();
  });

  it('redirects to sign in when the quote answers 401', async () => {
    setup(api(), quoteApi({ quote: vi.fn(() => Promise.reject(new UnauthorizedError())) }));
    expect(await screen.findByRole('heading', { name: 'Sign in page' })).toBeInTheDocument();
  });

  it('shows an error with retry when loading fails', async () => {
    setup(api({ load: vi.fn().mockRejectedValueOnce(new Error('x')).mockResolvedValue({ line, detail, configuration: null }) }), quoteApi());

    expect(await screen.findByText(/We could not load this plan line/)).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }));
    expect(await screen.findByRole('heading', { name: 'Compare service tiers' })).toBeInTheDocument();
  });
});

describe('quote helpers', () => {
  const draft = { part: 'both' as const, tierId: 't2', rooms: 4, roomTypeIds: ['r1', 'r1', 'r1', 'r1'], optionalAreaIds: ['a1'] };

  it('builds the quote body per part and ignores zero quantities', () => {
    expect(quoteBody('p1', draft, { x: 2, y: 0 })).toEqual({
      packageId: 'p1', scope: 'BOTH', tierId: 't2', rooms: 4, roomTypes: ['r1', 'r1', 'r1', 'r1'], areas: ['a1'], addOns: [{ addOnId: 'x', qty: 2 }],
    });
    expect(quoteBody('p1', { ...draft, part: 'ext' }, {})).toMatchObject({ scope: 'EXTERIOR', rooms: null, roomTypes: [], areas: ['a1'] });
    expect(quoteBody('p1', { ...draft, part: 'int' }, {})).toMatchObject({ scope: 'INTERIOR', rooms: 4, areas: [] });
    expect(quoteBody('p1', { ...draft, part: '' }, {})).toBeNull();
  });

  it('reads back only valid add-on picks', () => {
    sessionStorage.setItem('spark.addons.l1', JSON.stringify({ ok: 2, zero: 0, text: 'x', frac: 1.5 }));
    expect(readAddOnPicks('l1')).toEqual({ ok: 2 });
    sessionStorage.setItem('spark.addons.l2', '{not json');
    expect(readAddOnPicks('l2')).toEqual({});
    expect(readAddOnPicks('none')).toEqual({});
  });
});
