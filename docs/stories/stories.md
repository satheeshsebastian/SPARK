# Stories

34 stories in dependency order. Each owns files (.NET API under src/api, React under src/web, SQL Server migrations in src/api/Spark.Infrastructure), ACs, contracts and prototype screens.

## US-001 .NET solution, React app, CI and health check with SQL Server connectivity
- Epic: EP-008; use cases: UC-024
- Depends on: none
- ACs: AC-001
- Contracts: docs/blueprint/contracts/platform.md
- Screens: SCR-040 (sysstatus.html)
- Files: 18 (e.g. `Spark.sln`, `global.json`, `Directory.Build.props`)

## US-002 Register and sign in
- Epic: EP-001; use cases: UC-001
- Depends on: US-001
- ACs: AC-002, AC-003, AC-004
- Contracts: docs/blueprint/contracts/identity.md
- Screens: SCR-002 (register.html), SCR-003 (signin.html)
- Files: 11 (e.g. `src/api/Spark.Domain/Identity/Account.cs`, `src/api/Spark.Application/Identity/AccountService.cs`, `src/api/Spark.Infrastructure/Identity/AccountConfiguration.cs`)

## US-003 Role- and location-based access, customer/staff separation
- Epic: EP-008; use cases: UC-021
- Depends on: US-002
- ACs: AC-005, AC-006
- Contracts: docs/blueprint/contracts/identity.md
- Screens: SCR-037 (staffsignin.html), SCR-061 (roles.html)
- Files: 11 (e.g. `src/api/Spark.Domain/Authorization/StaffRole.cs`, `src/api/Spark.Application/Authorization/StaffRoleService.cs`, `src/api/Spark.Infrastructure/Authorization/StaffRoleConfiguration.cs`)

## US-004 Profile and multiple US homes
- Epic: EP-001; use cases: UC-002
- Depends on: US-002
- ACs: AC-007, AC-008, AC-009
- Contracts: docs/blueprint/contracts/identity.md
- Screens: SCR-005 (profile.html), SCR-006 (homes.html)
- Files: 11 (e.g. `src/api/Spark.Domain/Customers/CustomerProfile.cs`, `src/api/Spark.Application/Customers/CustomerProfileService.cs`, `src/api/Spark.Infrastructure/Customers/CustomerProfileConfiguration.cs`)

## US-005 Decorating preferences
- Epic: EP-001; use cases: UC-002
- Depends on: US-004
- ACs: AC-010
- Contracts: docs/blueprint/contracts/identity.md
- Screens: SCR-007 (preferences.html)
- Files: 9 (e.g. `src/api/Spark.Domain/Customers/Preference.cs`, `src/api/Spark.Application/Customers/PreferenceService.cs`, `src/api/Spark.Infrastructure/Customers/PreferenceConfiguration.cs`)

## US-006 Locations, service areas and location-scoped access
- Epic: EP-009; use cases: UC-025
- Depends on: US-003
- ACs: AC-011, AC-012, AC-013
- Contracts: docs/blueprint/contracts/admin.md
- Screens: SCR-047 (locations.html)
- Files: 9 (e.g. `src/api/Spark.Domain/Locations/Location.cs`, `src/api/Spark.Application/Locations/LocationService.cs`, `src/api/Spark.Infrastructure/Locations/LocationConfiguration.cs`)

## US-007 Catalog items: manage decor items (wreath, garland, lights, centerpiece)
- Epic: EP-010; use cases: UC-030
- Depends on: US-003
- ACs: AC-014, AC-015, AC-016
- Contracts: docs/blueprint/contracts/packages.md, docs/blueprint/contracts/admin.md
- Screens: SCR-051 (itemsadmin.html), SCR-052 (itemedit.html)
- Files: 11 (e.g. `src/api/Spark.Domain/Catalog/CatalogItem.cs`, `src/api/Spark.Application/Catalog/CatalogItemService.cs`, `src/api/Spark.Infrastructure/Catalog/CatalogItemConfiguration.cs`)

## US-008 Service tiers, categories and add-ons configuration
- Epic: EP-010; use cases: UC-032
- Depends on: US-007
- ACs: AC-017, AC-018, AC-019
- Contracts: docs/blueprint/contracts/packages.md, docs/blueprint/contracts/admin.md
- Screens: SCR-055 (tiersadmin.html), SCR-056 (addonsadmin.html)
- Files: 13 (e.g. `src/api/Spark.Domain/Catalog/Tier.cs`, `src/api/Spark.Application/Catalog/TierService.cs`, `src/api/Spark.Infrastructure/Catalog/TierConfiguration.cs`)

## US-009 Package administration: parts, items per tier, default rooms, extra-room price, windows, publish and retire
- Epic: EP-010; use cases: UC-031
- Depends on: US-007, US-008
- ACs: AC-020, AC-021, AC-022, AC-023, AC-024, AC-025, AC-026
- Contracts: docs/blueprint/contracts/packages.md, docs/blueprint/contracts/admin.md
- Screens: SCR-053 (packagesadmin.html), SCR-054 (packageedit.html)
- Files: 16 (e.g. `src/api/Spark.Domain/Packages/Package.cs`, `src/api/Spark.Application/Packages/PackageService.cs`, `src/api/Spark.Infrastructure/Packages/PackageConfiguration.cs`)

## US-010 Seasons and booking windows
- Epic: EP-007; use cases: UC-017
- Depends on: US-003
- ACs: AC-027
- Contracts: docs/blueprint/contracts/admin.md
- Screens: SCR-050 (seasons.html)
- Files: 9 (e.g. `src/api/Spark.Domain/AdminCatalog/Season.cs`, `src/api/Spark.Application/AdminCatalog/SeasonService.cs`, `src/api/Spark.Infrastructure/AdminCatalog/SeasonConfiguration.cs`)

## US-011 Package catalog, gallery filters and package detail with contents per tier
- Epic: EP-002; use cases: UC-006
- Depends on: US-009, US-010
- ACs: AC-028, AC-029, AC-030, AC-031
- Contracts: docs/blueprint/contracts/catalog.md, docs/blueprint/contracts/packages.md
- Screens: SCR-009 (packages.html), SCR-010 (gallery.html), SCR-011 (packagedetail.html)
- Files: 13 (e.g. `src/api/Spark.Domain/Catalog/PackageCatalog.cs`, `src/api/Spark.Application/Catalog/PackageCatalogService.cs`, `src/api/Spark.Infrastructure/Catalog/PackageCatalogConfiguration.cs`)

## US-012 Seasonal plan builder: home, seasons, years and package per season
- Epic: EP-002; use cases: UC-005
- Depends on: US-003, US-004, US-011
- ACs: AC-032, AC-033, AC-034
- Contracts: docs/blueprint/contracts/catalog.md
- Screens: SCR-012 (planbuilder.html)
- Files: 9 (e.g. `src/api/Spark.Domain/Plans/PlanLine.cs`, `src/api/Spark.Application/Plans/PlanLineService.cs`, `src/api/Spark.Infrastructure/Plans/PlanLineConfiguration.cs`)

## US-013 Package configuration: interior/exterior/both, room count and types, exterior areas
- Epic: EP-002; use cases: UC-029
- Depends on: US-012
- ACs: AC-035, AC-036, AC-037, AC-038, AC-039
- Contracts: docs/blueprint/contracts/packages.md, docs/blueprint/contracts/pricing.md
- Screens: SCR-013 (configure.html), SCR-014 (rooms.html)
- Files: 14 (e.g. `src/api/Spark.Domain/Plans/PackageSelection.cs`, `src/api/Spark.Application/Plans/PackageSelectionService.cs`, `src/api/Spark.Infrastructure/Plans/PackageSelectionConfiguration.cs`)

## US-014 Tier and add-on selection with live package pricing
- Epic: EP-003; use cases: UC-008
- Depends on: US-013
- ACs: AC-040, AC-041, AC-042, AC-043
- Contracts: docs/blueprint/contracts/pricing.md, docs/blueprint/contracts/packages.md
- Screens: SCR-015 (tiers.html), SCR-016 (addons.html)
- Files: 14 (e.g. `src/api/Spark.Domain/Pricing/QuoteCalculator.cs`, `src/api/Spark.Application/Pricing/QuoteCalculatorService.cs`, `src/api/Spark.Infrastructure/Pricing/QuoteCalculatorConfiguration.cs`)

## US-015 Specialty requests and custom quote flag
- Epic: EP-002; use cases: UC-007
- Depends on: US-013
- ACs: AC-044, AC-045
- Contracts: docs/blueprint/contracts/pricing.md
- Screens: SCR-017 (specialty.html)
- Files: 9 (e.g. `src/api/Spark.Domain/Plans/SpecialtyRequest.cs`, `src/api/Spark.Application/Plans/SpecialtyRequestService.cs`, `src/api/Spark.Infrastructure/Plans/SpecialtyRequestConfiguration.cs`)

## US-016 Discount engine: all eligible stack up to a cap
- Epic: EP-003; use cases: UC-008
- Depends on: US-014
- ACs: AC-046, AC-047, AC-048, AC-049
- Contracts: docs/blueprint/contracts/pricing.md
- Screens: SCR-018 (pricingsum.html)
- Files: 10 (e.g. `src/api/Spark.Domain/Pricing/DiscountRule.cs`, `src/api/Spark.Application/Pricing/DiscountRuleService.cs`, `src/api/Spark.Infrastructure/Pricing/DiscountRuleConfiguration.cs`)

## US-017 Tier-based loyalty points ledger and redemption
- Epic: EP-003; use cases: UC-009
- Depends on: US-016
- ACs: AC-050, AC-051, AC-052, AC-053, AC-054
- Contracts: docs/blueprint/contracts/pricing.md
- Screens: SCR-031 (loyalty.html)
- Files: 9 (e.g. `src/api/Spark.Domain/Loyalty/LoyaltyLedger.cs`, `src/api/Spark.Application/Loyalty/LoyaltyLedgerService.cs`, `src/api/Spark.Infrastructure/Loyalty/LoyaltyLedgerConfiguration.cs`)

## US-018 Service availability by address and serving location
- Epic: EP-001; use cases: UC-003
- Depends on: US-004, US-006
- ACs: AC-055, AC-056
- Contracts: docs/blueprint/contracts/catalog.md
- Screens: SCR-008 (availability.html)
- Files: 9 (e.g. `src/api/Spark.Domain/Locations/Availability.cs`, `src/api/Spark.Application/Locations/AvailabilityService.cs`, `src/api/Spark.Infrastructure/Locations/AvailabilityConfiguration.cs`)

## US-019 Single cart of package lines grouped by home or recipient
- Epic: EP-004; use cases: UC-010
- Depends on: US-015, US-014, US-016
- ACs: AC-057, AC-058, AC-059, AC-060, AC-061
- Contracts: docs/blueprint/contracts/cart-checkout.md
- Screens: SCR-019 (cart.html)
- Files: 9 (e.g. `src/api/Spark.Domain/Cart/Cart.cs`, `src/api/Spark.Application/Cart/CartService.cs`, `src/api/Spark.Infrastructure/Cart/CartConfiguration.cs`)

## US-020 Gift a package with non-refundable terms
- Epic: EP-004; use cases: UC-011
- Depends on: US-019
- ACs: AC-062, AC-063
- Contracts: docs/blueprint/contracts/cart-checkout.md
- Screens: SCR-020 (gift.html)
- Files: 9 (e.g. `src/api/Spark.Domain/Gifts/Gift.cs`, `src/api/Spark.Application/Gifts/GiftService.cs`, `src/api/Spark.Infrastructure/Gifts/GiftConfiguration.cs`)

## US-021 Checkout validation, sales tax and itemized summary
- Epic: EP-004; use cases: UC-013
- Depends on: US-019, US-018
- ACs: AC-064, AC-065, AC-066, AC-067, AC-068
- Contracts: docs/blueprint/contracts/cart-checkout.md
- Screens: SCR-021 (checkout.html)
- Files: 10 (e.g. `src/api/Spark.Domain/Checkout/CheckoutValidation.cs`, `src/api/Spark.Application/Checkout/CheckoutValidationService.cs`, `src/api/Spark.Infrastructure/Checkout/CheckoutValidationConfiguration.cs`)

## US-022 Hosted payment, order finalization and package snapshot
- Epic: EP-004; use cases: UC-013
- Depends on: US-021
- ACs: AC-069, AC-070, AC-071, AC-072, AC-073, AC-074
- Contracts: docs/blueprint/contracts/cart-checkout.md, docs/blueprint/contracts/orders.md
- Screens: SCR-023 (hosted.html), SCR-024 (confirmation.html), SCR-025 (payfail.html)
- Files: 16 (e.g. `src/api/Spark.Domain/Payments/PaymentSession.cs`, `src/api/Spark.Application/Payments/PaymentSessionService.cs`, `src/api/Spark.Infrastructure/Payments/PaymentSessionConfiguration.cs`)

## US-023 Gift redemption by recipient
- Epic: EP-004; use cases: UC-012
- Depends on: US-020, US-022, US-018
- ACs: AC-075, AC-076
- Contracts: docs/blueprint/contracts/cart-checkout.md
- Screens: SCR-026 (giftredeem.html)
- Files: 9 (e.g. `src/api/Spark.Domain/Gifts/GiftRedemption.cs`, `src/api/Spark.Application/Gifts/GiftRedemptionService.cs`, `src/api/Spark.Infrastructure/Gifts/GiftRedemptionConfiguration.cs`)

## US-024 Order history, tracking, package snapshot and change/cancellation requests
- Epic: EP-005; use cases: UC-014
- Depends on: US-022
- ACs: AC-077, AC-078, AC-079
- Contracts: docs/blueprint/contracts/orders.md
- Screens: SCR-027 (orders.html), SCR-028 (orderdetail.html), SCR-029 (changerequest.html)
- Files: 14 (e.g. `src/api/Spark.Domain/Orders/Order.cs`, `src/api/Spark.Application/Orders/OrderService.cs`, `src/api/Spark.Infrastructure/Orders/OrderConfiguration.cs`)

## US-025 Assistant chat: package recommendations, pricing and cart actions
- Epic: EP-006; use cases: UC-015
- Depends on: US-019, US-016
- ACs: AC-080, AC-081, AC-082
- Contracts: docs/blueprint/contracts/assistant.md, docs/blueprint/contracts/pricing.md
- Screens: SCR-032 (assistant.html)
- Files: 11 (e.g. `src/api/Spark.Domain/Assistant/AssistantChat.cs`, `src/api/Spark.Application/Assistant/AssistantChatService.cs`, `src/api/Spark.Infrastructure/Assistant/AssistantChatConfiguration.cs`)

## US-026 Assistant guardrails, Azure OpenAI adapter and staff handoff
- Epic: EP-006; use cases: UC-015, UC-016
- Depends on: US-025, US-022
- ACs: AC-083, AC-084, AC-085, AC-086
- Contracts: docs/blueprint/contracts/assistant.md
- Screens: SCR-033 (assistcart.html), SCR-034 (handoff.html), SCR-045 (handoffq.html)
- Files: 14 (e.g. `src/api/Spark.Domain/Assistant/AssistantGuard.cs`, `src/api/Spark.Application/Assistant/AssistantGuardService.cs`, `src/api/Spark.Infrastructure/Assistant/AssistantGuardConfiguration.cs`)

## US-027 Admin pricing, discount cap, tier points rates, gift terms and audit trail
- Epic: EP-007; use cases: UC-018
- Depends on: US-009, US-016
- ACs: AC-087, AC-088, AC-089
- Contracts: docs/blueprint/contracts/admin.md, docs/blueprint/contracts/pricing.md
- Screens: SCR-057 (pricingadmin.html), SCR-058 (discountsadmin.html), SCR-059 (loyaltyadmin.html), SCR-060 (audit.html)
- Files: 16 (e.g. `src/api/Spark.Domain/AdminPricing/PricingConfig.cs`, `src/api/Spark.Application/AdminPricing/PricingConfigService.cs`, `src/api/Spark.Infrastructure/AdminPricing/PricingConfigConfiguration.cs`)

## US-028 Location staff operations: capacity, bookings, specialty requests, refunds
- Epic: EP-007; use cases: UC-019
- Depends on: US-022, US-003, US-006
- ACs: AC-090, AC-091, AC-092, AC-093, AC-094
- Contracts: docs/blueprint/contracts/admin.md, docs/blueprint/contracts/orders.md
- Screens: SCR-041 (bookings.html), SCR-042 (orderadmin.html), SCR-043 (specialtyq.html), SCR-048 (capacity.html)
- Files: 15 (e.g. `src/api/Spark.Domain/Operations/Booking.cs`, `src/api/Spark.Application/Operations/BookingService.cs`, `src/api/Spark.Infrastructure/Operations/BookingConfiguration.cs`)

## US-029 Reporting: revenue and bookings by location, season and package
- Epic: EP-007; use cases: UC-020, UC-033
- Depends on: US-022, US-017, US-016, US-006, US-009
- ACs: AC-095, AC-096, AC-097
- Contracts: docs/blueprint/contracts/admin.md
- Screens: SCR-038 (reports.html), SCR-039 (reportpackages.html)
- Files: 12 (e.g. `src/api/Spark.Domain/Reporting/RevenueReport.cs`, `src/api/Spark.Application/Reporting/RevenueReportService.cs`, `src/api/Spark.Infrastructure/Reporting/RevenueReportConfiguration.cs`)

## US-030 Mobile-first responsive and accessible UI foundation
- Epic: EP-008; use cases: UC-022
- Depends on: US-001
- ACs: AC-098, AC-099, AC-100, AC-101
- Contracts: docs/blueprint/contracts/platform.md
- Screens: SCR-036 (errors.html), SCR-062 (design-system.html)
- Files: 12 (e.g. `src/web/src/styles/tokens.css`, `src/web/src/styles/app.css`, `src/web/src/styles/seasons.css`)

## US-031 Privacy: encryption, log hygiene, export and delete
- Epic: EP-008; use cases: UC-023
- Depends on: US-004
- ACs: AC-102, AC-103
- Contracts: docs/blueprint/contracts/identity.md
- Screens: SCR-035 (privacy.html)
- Files: 9 (e.g. `src/api/Spark.Domain/Privacy/DataSubject.cs`, `src/api/Spark.Application/Privacy/DataSubjectService.cs`, `src/api/Spark.Infrastructure/Privacy/DataSubjectConfiguration.cs`)

## US-032 Personalized home and full package browse
- Epic: EP-001; use cases: UC-004
- Depends on: US-005, US-011, US-017
- ACs: AC-104, AC-105
- Contracts: docs/blueprint/contracts/catalog.md
- Screens: SCR-001 (storefront.html), SCR-004 (home.html)
- Files: 11 (e.g. `src/api/Spark.Domain/Personalization/HomeFeed.cs`, `src/api/Spark.Application/Personalization/HomeFeedService.cs`, `src/api/Spark.Infrastructure/Personalization/HomeFeedConfiguration.cs`)

## US-033 Location staff management and change/cancellation request review
- Epic: EP-005; use cases: UC-026, UC-027
- Depends on: US-024, US-006
- ACs: AC-106, AC-107, AC-108
- Contracts: docs/blueprint/contracts/orders.md, docs/blueprint/contracts/admin.md
- Screens: SCR-049 (staffmgmt.html), SCR-044 (changereview.html)
- Files: 11 (e.g. `src/api/Spark.Domain/Staffing/StaffAccount.cs`, `src/api/Spark.Application/Staffing/StaffAccountService.cs`, `src/api/Spark.Infrastructure/Staffing/StaffAccountConfiguration.cs`)

## US-034 Pay in full or installments, opt-in auto-renew, failed-installment handling
- Epic: EP-004; use cases: UC-028
- Depends on: US-022, US-021
- ACs: AC-109, AC-110, AC-111, AC-112
- Contracts: docs/blueprint/contracts/cart-checkout.md
- Screens: SCR-022 (payoptions.html), SCR-030 (installments.html), SCR-046 (pastdueq.html)
- Files: 13 (e.g. `src/api/Spark.Domain/Payments/InstallmentPlan.cs`, `src/api/Spark.Application/Payments/InstallmentPlanService.cs`, `src/api/Spark.Infrastructure/Payments/InstallmentPlanConfiguration.cs`)

