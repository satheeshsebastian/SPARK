import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { Orders, type OrdersApi } from './Orders';
import { api, setup, summary } from './orderTestUtils';
import { UnauthorizedError } from './Profile';

describe('Orders (SCR-027)', () => {
  it('lists each order with its status and booking summary (AC-077)', async () => {
    setup(
      <Orders
        api={api({
          list: () => Promise.resolve([
            summary(),
            summary({ id: 'o2', orderNumber: 'SP-10311', status: 'COMPLETED', plan: 'Fall Cozy Home, exterior only', bookingSummary: ['Fall Cozy Home - Sep 12'], total: { minor: 64040 } }),
            summary({ id: 'o3', orderNumber: 'SP-10190', status: 'CHANGE_REQUESTED', openRequestNumber: 'CR-1' }),
          ]),
        })}
      />,
      '/orders',
    );
    const table = await screen.findByRole('table', { name: 'Orders' });
    expect(within(table).getByText('SP-ABCD1234')).toBeInTheDocument();
    expect(within(table).getByText('Confirmed')).toBeInTheDocument();
    expect(within(table).getByText('Completed')).toBeInTheDocument();
    expect(within(table).getByText('Change requested')).toBeInTheDocument();
    expect(within(table).getAllByText('Christmas Classic Evergreen (both parts) - Dec 14')).toHaveLength(2);
    expect(within(table).getByText('Fall Cozy Home - Sep 12')).toBeInTheDocument();
    expect(within(table).getAllByText('$2,316.55')).toHaveLength(2);
    expect(screen.getByRole('link', { name: 'Track order SP-ABCD1234' })).toHaveAttribute('href', '/orders/o1');
    expect(screen.getByRole('link', { name: 'View order SP-10311' })).toBeInTheDocument();
  });

  it('shows the empty state with a way to build a plan', async () => {
    setup(<Orders api={api({ list: () => Promise.resolve([]) })} />, '/orders');
    expect(await screen.findByText('No orders yet')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Build a plan' })).toBeInTheDocument();
  });

  it('shows the loading state first', () => {
    setup(<Orders api={api({ list: () => new Promise(() => undefined) })} />, '/orders');
    expect(screen.getByText('Loading orders...')).toBeInTheDocument();
  });

  it('shows the error state and retries', async () => {
    const list = vi.fn<OrdersApi['list']>().mockRejectedValueOnce(new Error('x')).mockResolvedValue([summary()]);
    setup(<Orders api={api({ list })} />, '/orders');
    expect(await screen.findByRole('alert')).toHaveTextContent('Orders could not be loaded');
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }));
    expect(await screen.findByText('SP-ABCD1234')).toBeInTheDocument();
  });

  it('sends a signed-out customer to sign in', async () => {
    setup(<Orders api={api({ list: () => Promise.reject(new UnauthorizedError()) })} />, '/orders');
    expect(await screen.findByText('Sign in page')).toBeInTheDocument();
  });
});
