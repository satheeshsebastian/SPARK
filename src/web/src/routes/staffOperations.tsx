import { Bookings } from '../admin/Bookings';
import { Capacity } from '../admin/Capacity';
import { OrderAdmin } from '../admin/OrderAdmin';
import { SpecialtyQueue } from '../admin/SpecialtyQueue';
import type { RouteDef } from './registry';

// Named staffOperations so it sorts after locations.tsx and staffPricing.tsx: the default redirect target (first route) stays unchanged.
export const routes: RouteDef[] = [
  { path: '/admin/bookings', element: <Bookings />, nav: { section: 'Operations', label: 'Bookings', order: 10 } },
  { path: '/admin/orders', element: <Bookings /> },
  { path: '/admin/orders/:id', element: <OrderAdmin /> },
  { path: '/admin/specialty', element: <SpecialtyQueue />, nav: { section: 'Operations', label: 'Specialty quote requests', order: 20 } },
  { path: '/admin/capacity', element: <Capacity />, nav: { section: 'Operations', label: 'Capacity and service areas', order: 30 } },
];
