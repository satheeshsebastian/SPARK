import { DesignSystem } from '../pages/DesignSystem';
import { Errors } from '../pages/Errors';
import type { RouteDef } from './registry';

export const routes: RouteDef[] = [
  { path: '/errors', element: <Errors kind="notfound" /> },
  { path: '/errors/forbidden', element: <Errors kind="forbidden" /> },
  { path: '/errors/server', element: <Errors kind="servererror" /> },
  { path: '/errors/offline', element: <Errors kind="offline" /> },
  { path: '/design-system', element: <DesignSystem /> },
];
