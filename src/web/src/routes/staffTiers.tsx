import { AddOnsAdmin } from '../admin/AddOnsAdmin';
import { TiersAdmin } from '../admin/TiersAdmin';
import type { RouteDef } from './registry';

export const routes: RouteDef[] = [
  { path: '/admin/tiers', element: <TiersAdmin />, nav: { section: 'Package catalog', label: 'Tiers, rooms, areas', order: 30 } },
  { path: '/admin/addons', element: <AddOnsAdmin />, nav: { section: 'Package catalog', label: 'Add-ons', order: 40 } },
];
