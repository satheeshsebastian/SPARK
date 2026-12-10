import { PayOptions } from '../pages/PayOptions';
import { Installments } from '../pages/Installments';
import type { RouteDef } from './registry';

export const routes: RouteDef[] = [
  { path: '/payment-options', element: <PayOptions /> },
  { path: '/installments', element: <Installments /> },
];
