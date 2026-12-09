import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { HostedPayment } from './HostedPayment';
import { UnauthorizedError } from './Profile';
import { api, session, setup } from './paymentTestUtils';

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
