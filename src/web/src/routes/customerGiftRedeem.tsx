import { GiftRedeem } from '../pages/GiftRedeem';
import type { RouteDef } from './registry';

export const routes: RouteDef[] = [{ path: '/gift/redeem/:token', element: <GiftRedeem /> }];
