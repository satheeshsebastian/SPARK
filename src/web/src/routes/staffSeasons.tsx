import { Seasons } from '../admin/Seasons';
import type { RouteDef } from './registry';

// Named staffSeasons so it sorts after locations.tsx: the default redirect target (first route) stays unchanged.
export const routes: RouteDef[] = [
  { path: '/admin/seasons', element: <Seasons />, nav: { section: 'Package catalog', label: 'Seasons and windows', order: 50 } },
];
