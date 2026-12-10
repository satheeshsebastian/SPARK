import { Home } from '../pages/Home';
import { Storefront } from '../pages/Storefront';
import type { RouteDef } from './registry';

export const routes: RouteDef[] = [
  { path: '/home', element: <Home /> },
  { path: '/storefront', element: <Storefront /> },
];
