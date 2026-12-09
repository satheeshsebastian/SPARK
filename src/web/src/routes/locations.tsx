import { Locations } from '../admin/Locations';
import type { RouteDef } from './registry';

export const routes: RouteDef[] = [
  {
    path: '/admin/locations',
    element: <Locations />,
    nav: { section: 'Locations', label: 'Locations', order: 10 },
  },
];
