import { PricingSummary } from '../pages/PricingSummary';
import type { RouteDef } from './registry';

export const routes: RouteDef[] = [{ path: '/pricing-summary/:quoteId', element: <PricingSummary /> }];
