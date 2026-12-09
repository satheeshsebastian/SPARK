import { screen, within } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { OrderDetail } from './OrderDetail';
import { api, detail, setup } from './orderTestUtils';
import { UnauthorizedError } from './Profile';

describe('OrderDetail (SCR-028)', () => {
  it('lists the snapshot exactly as purchased (AC-078)', async () => {
    setup(<OrderDetail api={api()} />, '/orders/o1');
    expect(await screen.findByRole('heading', { level: 1, name: 'Order SP-ABCD1234: confirmed' })).toBeInTheDocument();
    expect(screen.getByText(/Snapshot version 1/)).toBeInTheDocument();
    const snap = screen.getByRole('table', { name: 'Snapshot of purchased package' });
    expect(within(snap).getByText('Fall Cozy Home, 4 rooms: Living room, Dining room, Bedroom, Kitchen')).toBeInTheDocument();
    expect(within(snap).getByText('Entryway, Porch: Entryway: 2 Wreath; Porch: 4 Garland')).toBeInTheDocument();
    expect(within(snap).getByText('Extra wreath x1')).toBeInTheDocument();
    expect(within(snap).getAllByText('Signature')).toHaveLength(2);
    expect(within(snap).getByText('$690.00')).toBeInTheDocument(); // 4 rooms: base + 1 extra room
    const items = screen.getByRole('table', { name: 'Items and quantities as purchased' });
    expect(within(items).getByText('Interior: Living room')).toBeInTheDocument();
    expect(within(items).getByText('Mantel garland')).toBeInTheDocument();
    expect(within(items).getByText('Garland')).toBeInTheDocument();
    expect(screen.getByText('$2,316.55')).toBeInTheDocument();
    expect(screen.getByText(/Paid in full on Dec 8, 2026/)).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Request change or cancel' })).toHaveAttribute('href', '/orders/o1/change-request');
  });

  it('shows the service date and any change request', async () => {
    const d = detail();
    d.requests = [{ id: 'r1', number: 'CR-1A2B3C4D', orderId: 'o1', type: 'CHANGE', status: 'OPEN', reason: 'Move to Dec 16', createdUtc: '2026-12-09T10:00:00Z', locationName: 'Plano' }];
    setup(<OrderDetail api={api({ get: () => Promise.resolve(d) })} />, '/orders/o1');
    expect(await screen.findByText(/Fall Cozy Home \(both parts\): Dec 14, 2026 \(Maple Lane\)/)).toBeInTheDocument();
    expect(screen.getByText(/CR-1A2B3C4D: Change \(open\) - Move to Dec 16/)).toBeInTheDocument();
  });

  it('shows the loading state first', () => {
    setup(<OrderDetail api={api({ get: () => new Promise(() => undefined) })} />, '/orders/o1');
    expect(screen.getByText('Loading order...')).toBeInTheDocument();
  });

  it('shows an error when the order cannot be loaded', async () => {
    setup(<OrderDetail api={api({ get: () => Promise.reject(new Error('x')) })} />, '/orders/o1');
    expect(await screen.findByRole('alert')).toHaveTextContent('This order could not be loaded');
  });

  it('sends a signed-out customer to sign in', async () => {
    setup(<OrderDetail api={api({ get: () => Promise.reject(new UnauthorizedError()) })} />, '/orders/o1');
    expect(await screen.findByText('Sign in page')).toBeInTheDocument();
  });
});
