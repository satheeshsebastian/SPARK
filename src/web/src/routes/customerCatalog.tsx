import { Gallery } from '../pages/Gallery';
import { PackageDetail } from '../pages/PackageDetail';
import { Packages } from '../pages/Packages';
import type { RouteDef } from './registry';

export const routes: RouteDef[] = [
  { path: '/packages', element: <Packages /> },
  { path: '/gallery', element: <Gallery /> },
  { path: '/packages/:id', element: <PackageDetail /> },
];
