import { render } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { vi } from 'vitest';
import type { OrderDetailData, OrderSummary, OrdersApi } from './Orders';

export const summary = (over: Partial<OrderSummary> = {}): OrderSummary => ({
  id: 'o1', orderNumber: 'SP-ABCD1234', placedUtc: '2026-12-08T15:00:00Z', status: 'CONFIRMED', total: { minor: 231655 },
  plan: 'Christmas Classic Evergreen (both parts)', bookingSummary: ['Christmas Classic Evergreen (both parts) - Dec 14'], openRequestNumber: null, ...over,
});

export const detail = (over: Partial<OrderDetailData> = {}): OrderDetailData => ({
  summary: summary(), payMode: 'FULL', installmentCount: 1, amountPaidNow: { minor: 231655 }, total: { minor: 231655 }, requests: [],
  snapshot: {
    snapshotVersion: 1, configVersion: 'pv_1',
    lines: [{
      lineId: 'l1', packageName: 'Fall Cozy Home', tier: 'Signature', scope: 'BOTH', parts: ['Interior', 'Exterior'], description: 'Fall Cozy Home (both parts)',
      serviceDate: '2026-12-14', homeLabel: 'Maple Lane',
      interior: {
        defaultRooms: 3, rooms: 4, roomTypes: ['Living room', 'Dining room', 'Bedroom', 'Kitchen'], base: { minor: 56000 }, extraRooms: 1, extraRoomPrice: { minor: 13000 },
        items: [{ scope: 'Living room', item: 'Mantel garland', sku: 'MG', qty: 1, qualityNote: null }],
      },
      exterior: {
        areas: ['Entryway', 'Porch'], base: { minor: 43000 },
        items: [{ scope: 'Entryway', item: 'Wreath', sku: 'WR', qty: 2, qualityNote: null }, { scope: 'Porch', item: 'Garland', sku: 'GA', qty: 4, qualityNote: null }],
      },
      addOns: [{ item: 'Extra wreath', qty: 1, price: { minor: 2500 }, total: { minor: 2500 } }], total: { minor: 123946 },
    }],
  },
  ...over,
});

export const api = (over: Partial<OrdersApi> = {}): OrdersApi => ({
  list: vi.fn(() => Promise.resolve([summary()])),
  get: vi.fn(() => Promise.resolve(detail())),
  submit: vi.fn(() => Promise.resolve({
    status: 'ok' as const,
    request: { id: 'r1', number: 'CR-1A2B3C4D', orderId: 'o1', type: 'CHANGE' as const, status: 'OPEN' as const, reason: 'x', createdUtc: '2026-12-09T10:00:00Z', locationName: 'Plano' },
    message: 'staff review',
  })),
  ...over,
});

export function setup(ui: React.ReactElement, path: string) {
  render(
    <MemoryRouter initialEntries={[path]}>
      <Routes>
        <Route path="/orders" element={ui} />
        <Route path="/orders/:id" element={ui} />
        <Route path="/orders/:id/change-request" element={ui} />
        <Route path="/signin" element={<h1>Sign in page</h1>} />
        <Route path="/plan-builder" element={<h1>Plan builder page</h1>} />
      </Routes>
    </MemoryRouter>,
  );
}
