# Story plan (RUN-2026-12-08-spark-seasonal-decorating-platform-01)

> **STALE (rev. 1, TypeScript paths, 28 stories).** Generated from the run record; superseded by [stories.md](stories.md) rev. 2 (31 stories, .NET/SQL Server). Regenerate with `story plan` after the run record is reconciled (blueprint.md section 11).

## Epics
- EP-001: Accounts, homes and personalization
- EP-002: Catalog and seasonal plan design
- EP-003: Pricing, discounts and loyalty
- EP-004: Gifts, cart and checkout
- EP-005: Orders and post-purchase
- EP-006: AI assistant
- EP-007: Admin and service operations
- EP-008: Experience, security, privacy and platform

## Use cases
- UC-001 (Customer, EP-001): Register and sign in
- UC-002 (Customer, EP-001): Manage profile, homes and preferences
- UC-003 (Customer, EP-001): Check service availability for a home
- UC-004 (Customer, EP-001): Get personalized home and browse catalog
- UC-005 (Customer, EP-002): Build a seasonal plan for a home
- UC-006 (Customer, EP-002): Explore and select designs
- UC-007 (Customer, EP-002): Request specialty decor
- UC-008 (Customer, EP-003): Price a plan and apply discounts
- UC-009 (Customer, EP-003): Earn view and redeem loyalty points
- UC-010 (Customer, EP-004): Manage cart
- UC-011 (Purchaser, EP-004): Buy a gift package
- UC-012 (Recipient, EP-004): Redeem a gift
- UC-013 (Customer, EP-004): Check out and pay
- UC-014 (Customer, EP-005): Track orders and request changes
- UC-015 (Customer, EP-006): Plan with the AI assistant
- UC-016 (Customer, EP-006): Hand off to staff
- UC-017 (Staff, EP-007): Configure catalog and seasons
- UC-018 (Admin, EP-007): Configure pricing discounts gift and loyalty rules
- UC-019 (Staff, EP-007): Manage capacity bookings orders and refunds
- UC-020 (Staff, EP-007): View reports
- UC-021 (Customer and Staff, EP-008): Enforce role-based access
- UC-022 (Customer, EP-008): Use the site accessibly on any device
- UC-023 (Customer, EP-008): Protect and manage personal data
- UC-024 (Developer, EP-008): Bootstrap platform

## Stories
- **US-001** Platform foundation: monorepo, CI, health, config | epic EP-008 | use cases UC-024 | ACs AC-001 | deps - | files package.json,src/api/package.json,src/api/src/server.ts,src/web/package.json,src/web/src/main.tsx,.github/workflows/ci.yml,tests/api/health.test.ts | contracts docs/blueprint/contracts/platform.md | pages -
- **US-002** Register and sign in | epic EP-001 | use cases UC-001 | ACs AC-002,AC-003,AC-004 | deps US-001 | files src/api/src/modules/auth/auth.service.ts,src/web/src/pages/AuthPages.tsx,tests/api/auth.test.ts | contracts docs/blueprint/contracts/identity.md | pages docs/designs/01-auth-account.md
- **US-003** Role-based access and customer/staff separation | epic EP-008 | use cases UC-021 | ACs AC-005,AC-006 | deps US-002 | files src/api/src/modules/rbac/rbac.ts,tests/api/rbac.test.ts | contracts docs/blueprint/contracts/identity.md | pages -
- **US-004** Profile and multiple homes | epic EP-001 | use cases UC-002 | ACs AC-007,AC-008,AC-009 | deps US-002 | files src/api/src/modules/homes/homes.service.ts,src/web/src/pages/ProfileHomes.tsx,tests/api/homes.test.ts | contracts docs/blueprint/contracts/identity.md | pages docs/designs/01-auth-account.md
- **US-005** Decorating preferences | epic EP-001 | use cases UC-002 | ACs AC-010 | deps US-004 | files src/api/src/modules/preferences/preferences.service.ts,src/web/src/pages/Preferences.tsx,tests/api/preferences.test.ts | contracts docs/blueprint/contracts/identity.md | pages docs/designs/01-auth-account.md
- **US-006** Service availability by address | epic EP-001 | use cases UC-003 | ACs AC-011,AC-012 | deps US-004 | files src/api/src/modules/availability/availability.service.ts,src/web/src/components/AvailabilityBadge.tsx,tests/api/availability.test.ts | contracts docs/blueprint/contracts/catalog.md | pages docs/designs/01-auth-account.md
- **US-007** Design gallery, filters and detail | epic EP-002 | use cases UC-006 | ACs AC-013,AC-014,AC-015 | deps US-001 | files src/api/src/modules/catalog/designs.service.ts,src/web/src/pages/Gallery.tsx,src/web/src/pages/DesignDetail.tsx,tests/api/designs.test.ts | contracts docs/blueprint/contracts/catalog.md | pages docs/designs/02-home-catalog-loyalty.md
- **US-008** Seasonal plan builder | epic EP-002 | use cases UC-005 | ACs AC-016,AC-017,AC-018 | deps US-003,US-004,US-007 | files src/api/src/modules/plans/plans.service.ts,src/web/src/pages/PlanBuilder.tsx,tests/api/plans.test.ts | contracts docs/blueprint/contracts/catalog.md | pages docs/designs/03-plan-builder.md
- **US-009** Interior and exterior scope configuration | epic EP-002 | use cases UC-005 | ACs AC-019,AC-020 | deps US-008 | files src/api/src/modules/plans/scope.service.ts,src/web/src/components/ScopeConfigurator.tsx,tests/api/scope.test.ts | contracts docs/blueprint/contracts/catalog.md | pages docs/designs/03-plan-builder.md
- **US-010** Specialty requests and custom quote flag | epic EP-002 | use cases UC-007 | ACs AC-021,AC-022 | deps US-009 | files src/api/src/modules/plans/specialty.service.ts,src/web/src/components/SpecialtyRequest.tsx,tests/api/specialty.test.ts | contracts docs/blueprint/contracts/catalog.md | pages docs/designs/03-plan-builder.md
- **US-011** Service tiers and live pricing | epic EP-003 | use cases UC-008 | ACs AC-023,AC-024 | deps US-007,US-009 | files src/api/src/modules/pricing/tiers.service.ts,src/api/src/modules/pricing/price.engine.ts,src/web/src/components/TierPicker.tsx,tests/api/price.engine.test.ts | contracts docs/blueprint/contracts/pricing.md | pages docs/designs/03-plan-builder.md
- **US-012** Discount rules engine | epic EP-003 | use cases UC-008 | ACs AC-025,AC-026,AC-027 | deps US-011 | files src/api/src/modules/pricing/discount.engine.ts,tests/api/discount.engine.test.ts | contracts docs/blueprint/contracts/pricing.md | pages docs/designs/04-cart-checkout-gift.md
- **US-013** Loyalty points ledger and redemption | epic EP-003 | use cases UC-009 | ACs AC-028,AC-029,AC-030,AC-031 | deps US-012 | files src/api/src/modules/loyalty/loyalty.service.ts,src/web/src/pages/Loyalty.tsx,tests/api/loyalty.test.ts | contracts docs/blueprint/contracts/pricing.md | pages docs/designs/02-home-catalog-loyalty.md
- **US-014** Personalized home and full catalog browse | epic EP-001 | use cases UC-004 | ACs AC-032,AC-033 | deps US-005,US-007,US-013 | files src/api/src/modules/personalization/personalization.service.ts,src/web/src/pages/Home.tsx,tests/api/personalization.test.ts | contracts docs/blueprint/contracts/catalog.md | pages docs/designs/02-home-catalog-loyalty.md
- **US-015** Single cart grouped by home or recipient | epic EP-004 | use cases UC-010 | ACs AC-034,AC-035,AC-036 | deps US-010,US-011,US-012 | files src/api/src/modules/cart/cart.service.ts,src/web/src/pages/Cart.tsx,tests/api/cart.test.ts | contracts docs/blueprint/contracts/cart-checkout.md | pages docs/designs/04-cart-checkout-gift.md
- **US-016** Gift purchase | epic EP-004 | use cases UC-011 | ACs AC-037,AC-038 | deps US-015 | files src/api/src/modules/gifts/gift-purchase.service.ts,src/web/src/pages/GiftPurchase.tsx,tests/api/gift-purchase.test.ts | contracts docs/blueprint/contracts/cart-checkout.md | pages docs/designs/04-cart-checkout-gift.md
- **US-017** Checkout validation and itemized summary | epic EP-004 | use cases UC-013 | ACs AC-039,AC-040,AC-041 | deps US-015,US-006 | files src/api/src/modules/checkout/checkout.service.ts,src/web/src/pages/Checkout.tsx,tests/api/checkout.test.ts | contracts docs/blueprint/contracts/cart-checkout.md | pages docs/designs/04-cart-checkout-gift.md
- **US-018** Payment and order finalization | epic EP-004 | use cases UC-013 | ACs AC-042,AC-043,AC-044 | deps US-017 | files src/api/src/modules/payments/payments.service.ts,src/api/src/modules/payments/webhook.ts,src/web/src/pages/PaymentReturn.tsx,tests/api/payments.test.ts | contracts docs/blueprint/contracts/cart-checkout.md | pages docs/designs/04-cart-checkout-gift.md
- **US-019** Gift redemption by recipient | epic EP-004 | use cases UC-012 | ACs AC-045,AC-046 | deps US-016,US-018,US-006 | files src/api/src/modules/gifts/gift-redeem.service.ts,src/web/src/pages/GiftRedeem.tsx,tests/api/gift-redeem.test.ts | contracts docs/blueprint/contracts/cart-checkout.md | pages docs/designs/05-gift-redemption-orders.md
- **US-020** Order history, tracking and change requests | epic EP-005 | use cases UC-014 | ACs AC-047,AC-048 | deps US-018 | files src/api/src/modules/orders/orders.service.ts,src/web/src/pages/Orders.tsx,tests/api/orders.test.ts | contracts docs/blueprint/contracts/orders.md | pages docs/designs/05-gift-redemption-orders.md
- **US-021** Assistant chat: recommendations and cart actions | epic EP-006 | use cases UC-015 | ACs AC-049,AC-050 | deps US-015,US-012 | files src/api/src/modules/assistant/assistant.service.ts,src/api/src/modules/assistant/tools.ts,src/web/src/components/AssistantPanel.tsx,tests/api/assistant.test.ts | contracts docs/blueprint/contracts/assistant.md | pages docs/designs/06-assistant.md
- **US-022** Assistant guardrails and staff handoff | epic EP-006 | use cases UC-015,UC-016 | ACs AC-051,AC-052,AC-053 | deps US-021,US-018 | files src/api/src/modules/assistant/guardrails.ts,src/api/src/modules/assistant/handoff.service.ts,tests/api/assistant-guardrails.test.ts | contracts docs/blueprint/contracts/assistant.md | pages docs/designs/06-assistant.md
- **US-023** Admin catalog and season configuration | epic EP-007 | use cases UC-017 | ACs AC-054,AC-055,AC-056 | deps US-003,US-007 | files src/api/src/modules/admin/catalog.admin.ts,src/web/src/admin/CatalogAdmin.tsx,tests/api/catalog.admin.test.ts | contracts docs/blueprint/contracts/admin.md | pages docs/designs/07-admin-catalog-pricing.md
- **US-024** Admin pricing, rules and audit trail | epic EP-007 | use cases UC-018 | ACs AC-057,AC-058,AC-059 | deps US-023,US-012 | files src/api/src/modules/admin/pricing.admin.ts,src/api/src/modules/audit/audit.service.ts,src/web/src/admin/PricingAdmin.tsx,tests/api/pricing.admin.test.ts | contracts docs/blueprint/contracts/admin.md | pages docs/designs/07-admin-catalog-pricing.md
- **US-025** Staff operations: capacity, bookings, refunds | epic EP-007 | use cases UC-019 | ACs AC-060,AC-061,AC-062 | deps US-018,US-003 | files src/api/src/modules/ops/ops.service.ts,src/api/src/modules/ops/refunds.service.ts,src/web/src/admin/OpsAdmin.tsx,tests/api/ops.test.ts | contracts docs/blueprint/contracts/admin.md | pages docs/designs/08-admin-operations-reports.md
- **US-026** Reporting | epic EP-007 | use cases UC-020 | ACs AC-063 | deps US-018,US-013,US-012 | files src/api/src/modules/reports/reports.service.ts,src/web/src/admin/Reports.tsx,tests/api/reports.test.ts | contracts docs/blueprint/contracts/admin.md | pages docs/designs/08-admin-operations-reports.md
- **US-027** Responsive and accessible UI foundation | epic EP-008 | use cases UC-022 | ACs AC-064,AC-065,AC-066 | deps US-001 | files src/web/src/design-system/index.ts,src/web/src/design-system/Form.tsx,tests/web/a11y.test.tsx,tests/e2e/responsive.spec.ts | contracts docs/blueprint/contracts/platform.md | pages docs/designs/00-design-system.md
- **US-028** Privacy: encryption, log hygiene, export and delete | epic EP-008 | use cases UC-023 | ACs AC-067,AC-068 | deps US-004 | files src/api/src/modules/privacy/privacy.service.ts,src/api/src/lib/crypto.ts,tests/api/privacy.test.ts | contracts docs/blueprint/contracts/identity.md | pages docs/designs/01-auth-account.md

## Recommended build order
- Wave 1: [US-001]  (stories inside [ ] may run in parallel child instances; batches run serially)
- Wave 2: [US-002 || US-007 || US-027]  (stories inside [ ] may run in parallel child instances; batches run serially)
- Wave 3: [US-003] then [US-004]  (stories inside [ ] may run in parallel child instances; batches run serially)
- Wave 4: [US-005 || US-006 || US-023] then [US-008 || US-028]  (stories inside [ ] may run in parallel child instances; batches run serially)
- Wave 5: [US-009]  (stories inside [ ] may run in parallel child instances; batches run serially)
- Wave 6: [US-010 || US-011]  (stories inside [ ] may run in parallel child instances; batches run serially)
- Wave 7: [US-012]  (stories inside [ ] may run in parallel child instances; batches run serially)
- Wave 8: [US-013 || US-015 || US-024]  (stories inside [ ] may run in parallel child instances; batches run serially)
- Wave 9: [US-014 || US-016 || US-021] then [US-017]  (stories inside [ ] may run in parallel child instances; batches run serially)
- Wave 10: [US-018]  (stories inside [ ] may run in parallel child instances; batches run serially)
- Wave 11: [US-019 || US-020 || US-022 || US-025] then [US-026]  (stories inside [ ] may run in parallel child instances; batches run serially)

Parallel rule: only stories whose dependencies are integrated and that share no file or contract. Everything else is serialized.
