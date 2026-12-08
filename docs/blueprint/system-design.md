# System design — SPARK Seasonal Decorating Platform (rev. 2)

## Context
```
Customer browser (React SPA) --HTTPS--> ASP.NET Core API (/api/v1) --> SQL Server
Staff browser (React admin)  --HTTPS-->        |  --> Object storage + CDN (design images)
                                               |  --> Payment provider (hosted checkout, webhooks, refunds, saved methods)
                                               |  --> Tax service (sales tax by service address)
                                               |  --> Email provider (verification, receipts, gifts, renewal notices)
                                               |  --> Azure OpenAI (assistant, via server-side tool layer)
```
## Solution structure (modular monolith, one deployable API; Clean Architecture)
```
src/api/Spark.Domain/          entities, value objects (Money USD), domain services (pricing, discount, loyalty), no framework refs
src/api/Spark.Application/     use cases (commands/queries), ports (IPaymentProvider, ITaxService, IChatModel, IEmailSender, IClock), validators
src/api/Spark.Infrastructure/  EF Core (SQL Server), adapters (Stripe/PayPal/Adyen, tax, Azure OpenAI, email), background jobs
src/api/Spark.Api/             HTTP endpoints, auth, middleware, ProblemDetails mapping, OpenAPI
src/web/                       React 18 + Vite + TypeScript
tests/api/Spark.*.Tests        xUnit (unit, integration), tests/web (Vitest + Testing Library + axe), tests/e2e (Playwright)
```
Modules (folders per bounded context inside each project): auth, rbac, locations, homes, preferences, availability, catalog, plans, pricing, loyalty, cart, gifts, checkout, payments, installments, orders, change-requests, refunds, assistant, admin, ops, reports, audit, privacy. Rule: Domain depends on nothing; Application on Domain; Infrastructure and Api on Application. Assistant and storefront call the same Application services (ADR-002/004).

## Key flows
1. **Plan -> price:** SPA builds plan lines, calls `/pricing/quote`; engine = base price (tier x scope x rooms/areas x designs) + add-ons -> discounts (all eligible stack, capped) -> points (tier rate) -> sales tax (tax service) -> fees -> payment options (full / installments).
2. **Checkout:** validate (location capacity, dates, price version, promos, tax) -> capacity holds (15 min) -> customer picks pay mode and opt-in auto-renew -> provider hosted session -> signed webhook -> order `CONFIRMED` with immutable quote snapshot -> receipt -> holds become bookings. Failure/expiry releases holds. Installments: first charge now; later charges by a scheduled job using the provider's saved payment method; failure -> PAST_DUE and staff queue.
3. **Gift:** pays like any order; terms (non-refundable once sent) accepted at purchase; token emailed on send date; recipient redeems with address (routes to a location by postal code) + date -> booking.
4. **Change/cancel:** customer creates request; staff of the order's location approve/deny; customer notified; refund (if any) is a separate admin action (`refund.issue`).
5. **Loyalty:** ledger entries only; EARN when staff mark a line `COMPLETED` using the tier rate; REVERSAL on refund.
6. **Config change:** Central Admin creates an effective-dated version; quotes use the version at quote time; orders keep their snapshot.
7. **Location scope:** JWT carries `roles` and `locationIds`; repositories apply a location filter unless the caller is Central Admin; absence of scope = deny.

## Data model (logical, SQL Server)
customer, staff_user, staff_location_assignment, location, home, preference, season_window, design, design_image, room_type, exterior_area, style, service_area(location_id), capacity(location_id, area, date), capacity_hold, package, tier, addon, price_book(version), discount_rule, discount_cap_config, loyalty_rule(tier rates), loyalty_ledger, plan_line, cart, cart_line, gift, checkout_session, payment_event, order, order_line(location_id), payment_schedule(order_id, due_on, amount, status), auto_renew_consent, change_request, refund, specialty_request, handoff, assistant_session/message (redacted), audit_event (append-only), report views (revenue, bookings).

## Cross-cutting
- **Security:** ASP.NET Core authentication with JWT bearer, short TTL + refresh rotation, separate realms/audiences; policy-based authorization on role + location; password hashing via a strong adaptive hasher; rate limiting; security headers and CSP; FluentValidation on every endpoint; secrets from Key Vault/environment; `dotnet list package --vulnerable` and npm audit in CI; anti-forgery not needed for bearer tokens, SameSite cookies if cookies are used.
- **Privacy:** field-level encryption of address/phone/notes; log scrubbing (Serilog destructuring policy); export/delete; minimization in assistant prompts.
- **Observability:** structured logs with request id; metrics (checkout success, webhook lag, quote latency, installment failures, assistant handoff rate); alerts on webhook failures and payment/order mismatch.
- **Environments and rollback:** EF Core migrations expand/contract; feature flags for assistant, gifts, installments/auto-renew; rollback = redeploy previous image; destructive schema changes only after one backward-compatible release.
- **Performance targets (assumed, ASSUMPTION-020):** quote p95 < 500 ms; gallery p95 < 800 ms; assistant first token < 3 s.
- **Testing pyramid:** unit (engines, rules) > integration (API + SQL Server, webhook) > component (React + axe) > few e2e.

## Stack and commands (ADR-001, ADR-018)
.NET current LTS SDK, ASP.NET Core, EF Core (SQL Server), FluentValidation, Serilog, xUnit + FluentAssertions, Testcontainers (SQL Server) or LocalDB; React 18 + Vite + TypeScript + React Router + TanStack Query, Vitest + Testing Library + axe, Playwright.
Commands: `dotnet restore`, `dotnet format --verify-no-changes`, `dotnet build -warnaserror`, `dotnet test`; web: `npm ci`, `npm run lint`, `npm run typecheck`, `npm test`, `npm run build`; e2e: `npm run e2e`.
