import { PastDueQueue } from '../admin/PastDueQueue';
import type { RouteDef } from './registry';

export const routes: RouteDef[] = [
  { path: '/admin/past-due', element: <PastDueQueue />, nav: { section: 'Operations', label: 'Past-due installments', order: 50 } },
];
