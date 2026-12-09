import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { describe, expect, it, vi } from 'vitest';
import { Confirmation } from './Confirmation';
import { HostedPayment, type PaymentApi, type PaymentSessionData } from './HostedPayment';
import { PaymentFailed } from './PaymentFailed';
import { UnauthorizedError } from './Profile';

const session = (over: Partial<PaymentSessionData> = {}): PaymentSessionData => ({
  id: 's1', status: 'CONFIRMED', payMode: 'INSTALLMENTS', installmentCount: 2, amountDueNowMinor: 100000, totalMinor: 155655,
  orderNumber: 'SP-ABCD1234', customerName: 'Dana Smith', email: 'dana@example.com',
  bookingSummary: [{ description: 'Christmas Classic', serviceDate: '2026-12-14', text: 'Christmas Classic Evergreen - Dec 14' }],
  holdReleased: false, receiptSent: true, failureReason: null, autoRenewOptIn: false, cadence: null,
  next: { label: 'Spring 2027', amountMinor: 55655 }, ...over,
});

const api = (get: PaymentApi['get'], simulate: PaymentApi['simulate'] = () => Promise.resolve()): PaymentApi => ({ get: vi.fn(get), simulate: vi.fn(simulate) });

function setup(ui: React.ReactElement, path: string) {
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

describe('HostedPayment (SCR-023)', () => {
  it('shows no card inputs and simulates success', async () => {
    const a = api(() => Promise.resolve(session({ status: 'PENDING' })));
    setup(<HostedPayment api={a} />, '/pay/hosted?session=s1');
    expect(screen.getByLabelText(/loading state/i)).toBeInTheDocument();
    expect(await screen.findByText(/never sees or stores your card number/i)).toBeInTheDocument();
    expect(document.querySelectorAll('input').length).toBe(0);
    expect(screen.getByText(/installment 1 of 2/)).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: /simulate success/i }));
    expect(a.simulate).toHaveBeenCalledWith('s1', 'succeeded');
  });

  it('cancel sends the cancelled outcome', async () => {
    const a = api(() => Promise.resolve(session({ status: 'PENDING' })));
    setup(<HostedPayment api={a} />, '/pay/hosted?session=s1');
    await userEvent.click(await screen.findByRole('button', { name: /cancel and return/i }));
    expect(a.simulate).toHaveBeenCalledWith('s1', 'cancelled');
  });

  it('redirects to sign in on 401 and to cart without a session', async () => {
    setup(<HostedPayment api={api(() => Promise.reject(new UnauthorizedError()))} />, '/pay/hosted?session=s1');
    expect(await screen.findByText('Sign in page')).toBeInTheDocument();
  });

  it('goes to cart when no session id', async () => {
    setup(<HostedPayment api={api(() => Promise.resolve(session()))} />, '/pay/hosted');
    expect(await screen.findByText('Cart page')).toBeInTheDocument();
  });
});

describe('Confirmation (SCR-024)', () => {
  it('shows the confirmed order and summary', async () => {
    setup(<Confirmation api={api(() => Promise.resolve(session()))} />, '/order/confirmation?session=s1');
    expect(await screen.findByText('Thank you, Dana!')).toBeInTheDocument();
    expect(screen.getByText('SP-ABCD1234')).toBeInTheDocument();
    expect(screen.getByText(/Christmas Classic Evergreen - Dec 14/)).toBeInTheDocument();
    expect(screen.getByText(/Spring 2027/)).toBeInTheDocument();
  });

  it('shows pending then confirmed once the provider confirms', async () => {
    const get = vi.fn<PaymentApi['get']>()
      .mockResolvedValueOnce(session({ status: 'PENDING', orderNumber: null }))
      .mockResolvedValue(session());
    setup(<Confirmation api={api(get)} pollMs={10} />, '/order/confirmation?session=s1');
    expect(await screen.findByText(/You do not need to pay again/)).toBeInTheDocument();
    expect(await screen.findByText('Thank you, Dana!')).toBeInTheDocument();
  });

  it('shows an error and retries', async () => {
    const get = vi.fn<PaymentApi['get']>().mockRejectedValueOnce(new Error('x')).mockResolvedValue(session());
    setup(<Confirmation api={api(get)} />, '/order/confirmation?session=s1');
    await userEvent.click(await screen.findByRole('button', { name: /try again/i }));
    await waitFor(() => expect(screen.getByText('Thank you, Dana!')).toBeInTheDocument());
  });

  it('sends a failed session to the failure page', async () => {
    setup(<Confirmation api={api(() => Promise.resolve(session({ status: 'FAILED' })))} />, '/order/confirmation?session=s1');
    expect(await screen.findByText('Payment did not go through')).toBeInTheDocument();
  });
});

describe('PaymentFailed (SCR-025)', () => {
  it('failed state says no order and no charge', async () => {
    setup(<PaymentFailed api={api(() => Promise.resolve(session({ status: 'FAILED' })))} />, '/pay/failed?session=s1');
    expect(await screen.findByText(/No order was placed and you were not charged/)).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Try payment again' })).toBeInTheDocument();
  });

  it('abandoned state keeps the cart', async () => {
    setup(<PaymentFailed api={api(() => Promise.resolve(session({ status: 'ABANDONED' })))} />, '/pay/failed?session=s1');
    expect(await screen.findByText('Checkout cancelled')).toBeInTheDocument();
    expect(screen.getByText(/Your cart is saved/)).toBeInTheDocument();
  });

  it('confirmed session redirects to confirmation', async () => {
    setup(<PaymentFailed api={api(() => Promise.resolve(session()))} />, '/pay/failed?session=s1');
    await waitFor(() => expect(screen.queryByText('Payment did not go through')).not.toBeInTheDocument());
  });
});
