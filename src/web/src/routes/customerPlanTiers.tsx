import { PlanAddOns } from '../pages/PlanAddOns';
import { PlanTiers } from '../pages/PlanTiers';
import type { RouteDef } from './registry';

export const routes: RouteDef[] = [
  { path: '/plan-builder/:lineId/tiers', element: <PlanTiers /> },
  { path: '/plan-builder/:lineId/addons', element: <PlanAddOns /> },
];
