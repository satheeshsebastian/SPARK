import { StaffMgmt } from '../admin/StaffMgmt';
import { ChangeReview } from '../admin/ChangeReview';
import type { RouteDef } from './registry';

// Staff management (SCR-049) and the change/cancellation review queue (SCR-044). A new route file only; no shared file is edited.
export const routes: RouteDef[] = [
  { path: '/admin/staff', element: <StaffMgmt />, nav: { section: 'Locations', label: 'Location staff', order: 30 } },
  { path: '/admin/change-requests', element: <ChangeReview />, nav: { section: 'Operations', label: 'Change and cancel review', order: 40 } },
];
