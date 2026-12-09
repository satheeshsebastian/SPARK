import { Reports } from '../admin/Reports';
import { ReportPackages } from '../admin/ReportPackages';
import type { RouteDef } from './registry';

export const routes: RouteDef[] = [
  { path: '/admin/reports', element: <Reports />, nav: { section: 'Overview', label: 'Reports', order: 10 } },
  { path: '/admin/reports/packages', element: <ReportPackages />, nav: { section: 'Overview', label: 'Reports by package', order: 20 } },
];
