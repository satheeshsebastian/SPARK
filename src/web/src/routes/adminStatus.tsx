import { SystemStatus } from '../admin/SystemStatus';
import type { RouteDef } from './registry';

export const routes: RouteDef[] = [
  {
    path: '/admin/status',
    element: <SystemStatus />,
    nav: { section: 'Overview', label: 'System status', order: 30 },
  },
];
