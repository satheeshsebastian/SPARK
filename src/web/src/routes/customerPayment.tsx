import { Confirmation } from '../pages/Confirmation';
import { HostedPayment } from '../pages/HostedPayment';
import { PaymentFailed } from '../pages/PaymentFailed';
import type { RouteDef } from './registry';

export const routes: RouteDef[] = [
  { path: '/pay/hosted', element: <HostedPayment /> },
  { path: '/order/confirmation', element: <Confirmation /> },
  { path: '/pay/failed', element: <PaymentFailed /> },
];
