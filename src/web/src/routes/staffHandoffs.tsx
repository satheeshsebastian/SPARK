import { HandoffQueue } from '../admin/HandoffQueue';
import type { RouteDef } from './registry';

export const routes: RouteDef[] = [
  { path: '/admin/handoffs', element: <HandoffQueue />, nav: { section: 'Operations', label: 'Assistant hand-offs', order: 40 } },
];
