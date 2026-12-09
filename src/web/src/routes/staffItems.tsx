import { ItemEdit } from '../admin/ItemEdit';
import { Items } from '../admin/Items';
import type { RouteDef } from './registry';

// Named staffItems so it sorts after locations.tsx: the default redirect target (first route) stays unchanged.
export const routes: RouteDef[] = [
  { path: '/admin/items', element: <Items />, nav: { section: 'Package catalog', label: 'Catalog items', order: 20 } },
  { path: '/admin/items/new', element: <ItemEdit /> },
  { path: '/admin/items/:id', element: <ItemEdit /> },
];
