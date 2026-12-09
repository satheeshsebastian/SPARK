import { Roles } from '../admin/Roles';
import { StaffSignIn } from '../admin/StaffSignIn';
import type { RouteDef } from './registry';

export const routes: RouteDef[] = [
  { path: '/staff/signin', element: <StaffSignIn /> },
  {
    path: '/admin/roles',
    element: <Roles />,
    nav: { section: 'Pricing and access', label: 'Roles and permissions', order: 50 },
  },
];
