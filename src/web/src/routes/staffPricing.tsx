import { AuditLog } from '../admin/AuditLog';
import { DiscountsAdmin } from '../admin/DiscountsAdmin';
import { LoyaltyAdmin } from '../admin/LoyaltyAdmin';
import { PricingAdmin } from '../admin/PricingAdmin';
import type { RouteDef } from './registry';

// Named staffPricing so it sorts after locations.tsx: the default redirect target (first route) stays unchanged.
export const routes: RouteDef[] = [
  { path: '/admin/pricing', element: <PricingAdmin />, nav: { section: 'Pricing and access', label: 'Prices and gift terms', order: 10 } },
  { path: '/admin/discounts', element: <DiscountsAdmin />, nav: { section: 'Pricing and access', label: 'Discounts and cap', order: 20 } },
  { path: '/admin/loyalty', element: <LoyaltyAdmin />, nav: { section: 'Pricing and access', label: 'Loyalty rules', order: 30 } },
  { path: '/admin/audit', element: <AuditLog />, nav: { section: 'Pricing and access', label: 'Audit log', order: 40 } },
];
