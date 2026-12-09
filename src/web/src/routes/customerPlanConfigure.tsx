import { PlanConfigure } from '../pages/PlanConfigure';
import { PlanRooms } from '../pages/PlanRooms';
import type { RouteDef } from './registry';

export const routes: RouteDef[] = [
  { path: '/plan-builder/:lineId/configure', element: <PlanConfigure /> },
  { path: '/plan-builder/:lineId/rooms', element: <PlanRooms /> },
];
