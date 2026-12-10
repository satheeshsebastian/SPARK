import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { Confirmation } from './Confirmation';
import { type PaymentApi } from './HostedPayment';
import { api, session, setup } from './paymentTestUtils';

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
    setup(<Confirmation api={api(get)} pollMs={400} />, '/order/confirmation?session=s1');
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
