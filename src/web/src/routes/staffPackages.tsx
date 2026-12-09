import { PackageEdit } from '../admin/PackageEdit';
import { PackagesAdmin } from '../admin/PackagesAdmin';
import type { RouteDef } from './registry';

export const routes: RouteDef[] = [
  { path: '/admin/packages', element: <PackagesAdmin />, nav: { section: 'Package catalog', label: 'Packages', order: 10 } },
  { path: '/admin/packages/new', element: <PackageEdit /> },
  { path: '/admin/packages/:id', element: <PackageEdit /> },
];
