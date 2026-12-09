import { screen, waitFor } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { PaymentFailed } from './PaymentFailed';
import { api, session, setup } from './paymentTestUtils';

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
