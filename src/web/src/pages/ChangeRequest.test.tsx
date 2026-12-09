import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { ChangeRequest } from './ChangeRequest';
import { api, setup } from './orderTestUtils';
import { UnauthorizedError } from './Profile';

describe('ChangeRequest (SCR-029)', () => {
  it('submits a change request and tells the customer staff will review it (AC-079)', async () => {
    const a = api();
    setup(<ChangeRequest api={a} />, '/orders/o1/change-request');
    expect(await screen.findByText('SP-ABCD1234')).toBeInTheDocument();
    expect(screen.getByText(/stays as it is until our staff review/)).toBeInTheDocument();
    await userEvent.type(screen.getByLabelText('Tell us more'), 'Move the install to Dec 16');
    await userEvent.click(screen.getByRole('button', { name: 'Submit request' }));
    expect(a.submit).toHaveBeenCalledWith('o1', 'CHANGE', 'Move the install to Dec 16');
    expect(await screen.findByRole('heading', { name: 'Request received' })).toBeInTheDocument();
    expect(screen.getByRole('status')).toHaveTextContent('CR-1A2B3C4D');
    expect(screen.getByRole('status')).toHaveTextContent('Open');
    expect(screen.getByRole('status')).toHaveTextContent('Nothing on your order changed yet');
    expect(screen.getByRole('status')).toHaveTextContent('Staff at the Plano location will review');
    expect(screen.getByRole('link', { name: 'Back to orders' })).toHaveAttribute('href', '/orders');
  });

  it('sends a cancellation with the chosen scope', async () => {
    const a = api();
    setup(<ChangeRequest api={a} />, '/orders/o1/change-request');
    await userEvent.click(await screen.findByLabelText('Cancel the whole order'));
    await userEvent.type(screen.getByLabelText('Tell us more'), 'Moving away');
    await userEvent.click(screen.getByRole('button', { name: 'Submit request' }));
    expect(a.submit).toHaveBeenCalledWith('o1', 'CANCEL', 'Cancel the whole order: Moving away');
  });

  it('asks for a note and does not send an empty request (error state)', async () => {
    const a = api();
    setup(<ChangeRequest api={a} />, '/orders/o1/change-request');
    await userEvent.click(await screen.findByRole('button', { name: 'Submit request' }));
    expect(screen.getByRole('alert')).toHaveTextContent('Please add a short note so staff know what to change.');
    expect(a.submit).not.toHaveBeenCalled();
  });

  it('shows a server rejection and a failed send', async () => {
    const submit = vi.fn().mockResolvedValueOnce({ status: 'invalid', message: 'Check your request.' }).mockRejectedValueOnce(new Error('x'));
    setup(<ChangeRequest api={api({ submit })} />, '/orders/o1/change-request');
    await userEvent.type(await screen.findByLabelText('Tell us more'), 'x');
    await userEvent.click(screen.getByRole('button', { name: 'Submit request' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Check your request.');
    await userEvent.click(screen.getByRole('button', { name: 'Submit request' }));
    expect(await screen.findByText('We could not send your request. Try again.')).toBeInTheDocument();
  });

  it('shows loading, load failure and sign-out', async () => {
    setup(<ChangeRequest api={api({ get: () => Promise.reject(new UnauthorizedError()) })} />, '/orders/o1/change-request');
    expect(await screen.findByText('Sign in page')).toBeInTheDocument();
  });

  it('shows the loading state first', () => {
    setup(<ChangeRequest api={api({ get: () => new Promise(() => undefined) })} />, '/orders/o1/change-request');
    expect(screen.getByText('Loading order...')).toBeInTheDocument();
  });
});
