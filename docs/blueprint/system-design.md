# System design — SPARK Seasonal Decorating Platform (package model)

## Context
```
Customer browser (React SPA) --HTTPS--> ASP.NET Core API (/api/v1) --> SQL Server
Staff browser (React admin)  --HTTPS-->        |  --> Object storage + CDN (package images)
                                               |  --> Payment provider (hosted checkout, webhooks, refunds, saved methods)
                                               |  --> Tax service (sales tax by service address)
                                               |  --> Email provider (verification, receipts, gifts, renewal notices)
                                               |  --> Azure OpenAI (assistant, via server-side tool layer)
```
## Solution structure (modular monolith, one deployable API; Clean Architecture)
```
src/api/Spark.Domain/          entities, value objects (Money USD), domain services (pricing, discount, loyalty, room rules), no framework refs
src/api/Spark.Application/     use cases (commands/queries), ports (IPaymentProvider, ITaxService, IChatModel, IEmailSender, IClock), validators
src/api/Spark.Infrastructure/  EF Core (SQL Server), adapters (payment, tax, Azure OpenAI, email), background jobs, migrations
src/api/Spark.Api/             HTTP endpoints, auth, middleware, ProblemDetails mapping, OpenAPI
src/web/                       React 18 + Vite + TypeScript
tests/api/Spark.*.Tests        xUnit; tests/web Vitest + Testing Library + axe; tests/e2e Playwright
```
Bounded contexts (folders per project): Identity, Authorization, Customers, Locations, Catalog (items, tiers, room types, add-ons), Packages, Plans, Pricing, Loyalty, Cart, Gifts, Checkout, Payments, Orders, Assistant, AdminPricing, Operations, Reporting, Privacy, Audit. Domain depends on nothing; Application on Domain; Infrastructure and Api on Application. Assistant and storefront call the same Application services (ADR-002/004).

## Package data model (BMAD-Q18..Q21; ADR-020..024)
```
CatalogItem(Id, Sku*, Name, Category, Unit, IsActive, Version)
RoomType(Id, Name)                      ExteriorArea(Id, Name, IsOptionalDefault)
Tier(Id, Code = ESSENTIAL|SIGNATURE|PREMIUM, Name, Rank, LoyaltyEarnRate)
Package(Id, Name, Collection = FALL|SPRING|CHRISTMAS|SUMMER, Status = DRAFT|PUBLISHED|RETIRED,
        DefaultRooms N, MaxRooms, SeasonWindowId, Version, Description, ImageId + AltText)
PackagePart(Id, PackageId, Kind = INTERIOR|EXTERIOR)               -- exactly two per package
PackagePartPrice(PartId, TierId, BasePrice, ExtraRoomPrice?)       -- Interior: base incl. N rooms + price per extra room; Exterior: base
PackageScope(Id, PartId, RoomTypeId? | ExteriorAreaId?, IsOptional, OptionalPrice?)  -- items are attached per room type or per area
PackageItem(Id, ScopeId, CatalogItemId, TierId, Quantity, QualityNote)   -- quantity/quality per tier
AddOn(Id, CatalogItemId, Price, MaxQuantity); PackageAddOn(PackageId, AddOnId)   -- optional extra items allowed per package
PlanLine(Id, HomeId, Season, Year, PackageId, Scope = INTERIOR|EXTERIOR|BOTH, TierId, RoomCount, RoomTypes[], Areas[], AddOns[], GiftRecipient?)
OrderLine(..., Snapshot JSON, SnapshotVersion)  -- immutable copy (ADR-022)
```
Indexes: unique (Package, Kind); unique (Part, Tier) on prices; unique Sku; filtered index on Status = PUBLISHED. Config entities are effective-dated/versioned (ADR-006).

## Pricing and room rules (ADR-002, ADR-021, ADR-024)
- `price(line) = [Interior ? PartPrice(Interior, tier).Base + max(0, rooms - N) x ExtraRoomPrice(tier) : 0] + [Exterior ? PartPrice(Exterior, tier).Base + sum(optional areas selected) : 0] + sum(addOn.Price x qty)`.
- Room rules (data): `rooms >= N` (default included), `rooms <= MaxRooms`, room types chosen per room (repeats allowed), room types must be active.
- Validation errors return ProblemDetails codes: `PART_REQUIRED`, `ROOMS_BELOW_DEFAULT`, `ROOMS_ABOVE_MAX`, `ADDON_NOT_ALLOWED`, `PACKAGE_NOT_AVAILABLE`.
- Worked sample (placeholder): Fall Cozy Home, Signature, both parts, 4 rooms, 2 add-ons = 560 + 130 + 430 + 70 = $1,190 before discounts.
- Discounts (all eligible stack, capped) -> points (tier rate) -> tax (tax service) -> fees -> payment options.

## Key flows
1. **Browse -> configure -> price:** catalog/gallery query published packages in their window; the detail endpoint returns both parts, scopes, items and quantities per tier; the configurator calls `/pricing/quote` on every change.
2. **Checkout:** validate (location capacity, dates, config version, promos, tax) -> capacity holds -> pay mode and opt-in auto-renew -> provider hosted session -> signed webhook -> order `CONFIRMED` **with the package snapshot** -> receipt -> holds become bookings. Failure/expiry releases holds. Installments run later from saved methods; failure -> PAST_DUE + staff queue.
3. **Gift:** pays like any order; terms accepted; token emailed; recipient redeems with address and date -> booking.
4. **Change/cancel:** customer request -> location staff decision -> refund is a separate admin action.
5. **Catalog administration:** Central Admin edits items, tiers, room types, areas, add-ons and packages in DRAFT; publish validates (both parts, all tiers priced, items per tier, N >= 1, add-on references, image alt text); a published package edit creates a new version; retire hides it from new carts only.
6. **Reporting:** report views aggregate order snapshots by package, part, tier, location, season; revenue net of refunds.
7. **Location scope:** token carries roles and locationIds; repositories filter unless Central Admin; deny by default.

## Data model (other entities, logical)
customer, staff_user, staff_location_assignment, location, home, preference, season_window, service_area, capacity, capacity_hold, discount_rule, discount_cap_config, loyalty_rule(tier rates), loyalty_ledger, cart, cart_line, gift, checkout_session, payment_event, order, order_line(location_id, snapshot), payment_schedule, auto_renew_consent, change_request, refund, specialty_request, handoff, assistant_session/message (redacted), audit_event (append-only), report views.

## Cross-cutting
- **Security:** JWT bearer, short TTL + refresh rotation, separate customer/staff audiences; policy-based authorization (role + location); rate limiting; CSP and security headers; FluentValidation on every endpoint; secrets in Key Vault; dependency audit in CI.
- **Privacy:** field-level encryption of address/phone/notes; log scrubbing; export/delete; minimization in assistant prompts.
- **Observability:** structured logs with request id; metrics (checkout success, webhook lag, quote latency, installment failures, hand-off rate); alerts on webhook failure.
- **Environments and rollback:** EF Core migrations expand/contract; feature flags (assistant, gifts, installments/auto-renew); rollback = redeploy previous image.
- **Performance targets (ASSUMPTION-020):** quote p95 < 500 ms; catalog/detail p95 < 800 ms; assistant first token < 3 s.
- **Testing pyramid:** unit (pricing engine, room rules, discount cap, snapshot) > integration (API + SQL Server, webhook) > component (React + axe) > few e2e.

## Stack and commands (ADR-001, ADR-018)
.NET current LTS, ASP.NET Core, EF Core (SQL Server), FluentValidation, Serilog, xUnit + FluentAssertions, Testcontainers; React 18 + Vite + TypeScript + React Router + TanStack Query, Vitest + Testing Library + axe, Playwright.
Commands: `dotnet restore`, `dotnet format --verify-no-changes`, `dotnet build -warnaserror`, `dotnet test`; web: `npm ci`, `npm run lint`, `npm run typecheck`, `npm test`, `npm run build`; e2e: `npm run e2e`.

## File ownership (by story)
Each story owns the paths listed in [stories.md](../stories/stories.md) and the run record (`story add --files`): Domain/Application/Infrastructure/Api folders per bounded context, tests in `tests/api/...`, web pages in `src/web/src/pages` and `src/web/src/admin`. Shared foundations (solution, CI, tokens) belong to US-001 and US-030; no two stories own the same file.
