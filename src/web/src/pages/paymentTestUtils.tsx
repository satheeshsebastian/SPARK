import { render } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { vi } from 'vitest';
import { type PaymentApi, type PaymentSessionData } from './HostedPayment';
import { PaymentFailed } from './PaymentFailed';

export const session = (over: Partial<PaymentSessionData> = {}): PaymentSessionData => ({
  id: 's1', status: 'CONFIRMED', payMode: 'INSTALLMENTS', installmentCount: 2, amountDueNowMinor: 100000, totalMinor: 155655,
  orderNumber: 'SP-ABCD1234', customerName: 'Dana Smith', email: 'dana@example.com',
  bookingSummary: [{ description: 'Christmas Classic', serviceDate: '2026-12-14', text: 'Christmas Classic Evergreen - Dec 14' }],
  holdReleased: false, receiptSent: true, failureReason: null, autoRenewOptIn: false, cadence: null,
  next: { label: 'Spring 2027', amountMinor: 55655 }, ...over,
});

export const api = (get: PaymentApi['get'], simulate: PaymentApi['simulate'] = () => Promise.resolve()): PaymentApi => ({ get: vi.fn(get), simulate: vi.fn(simulate) });

export function setup(ui: React.ReactElement, path: string) {
  render(
    <MemoryRouter initialEntries={[path]}>
      <Routes>
        <Route path="/pay/hosted" element={ui} />
        <Route path="/order/confirmation" element={ui} />
        <Route path="/pay/failed" element={path.startsWith('/pay/failed') ? ui : <PaymentFailed api={api(() => Promise.resolve(session({ status: 'FAILED' })))} />} />
        <Route path="/signin" element={<h1>Sign in page</h1>} />
        <Route path="/cart" element={<h1>Cart page</h1>} />
      </Routes>
    </MemoryRouter>,
  );
}
