import { Homes } from '../pages/Homes';
import { Profile } from '../pages/Profile';
import type { RouteDef } from './registry';

export const routes: RouteDef[] = [
  { path: '/account/profile', element: <Profile /> },
  { path: '/account/homes', element: <Homes /> },
];
