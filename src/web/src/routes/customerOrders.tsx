import { ChangeRequest } from '../pages/ChangeRequest';
import { OrderDetail } from '../pages/OrderDetail';
import { Orders } from '../pages/Orders';
import type { RouteDef } from './registry';

export const routes: RouteDef[] = [
  { path: '/orders', element: <Orders /> },
  { path: '/orders/:id', element: <OrderDetail /> },
  { path: '/orders/:id/change-request', element: <ChangeRequest /> },
];
