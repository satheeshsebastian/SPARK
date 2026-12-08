# System design — SPARK Seasonal Decorating Platform

## Context
```
Customer browser (React SPA) --HTTPS--> API (Node/TS, /api/v1) --> PostgreSQL
Staff browser (React admin)  --HTTPS-->        |  --> Object storage + CDN (design images)
                                               |  --> Payment provider (hosted checkout, webhooks, refunds)
                                               |  --> Email provider (verification, receipts, gifts)
                                               |  --> LLM provider (assistant, via server-side tool layer)
```
## Modules (modular monolith, one deployable API; src/api/src/modules/*)
auth, rbac, homes, preferences, availability, catalog (designs), plans, pricing (price engine, discount engine, tiers), loyalty, cart, gifts, checkout, payments, orders, assistant, admin, ops, reports, audit, privacy. Domain services are framework-free; HTTP routes are thin. Assistant and storefront call the same services (ADR-002/004).

## Key flows
1. **Plan -> price:** SPA builds plan lines (`/plans`), calls `/pricing/quote`; engine = base price (tier x scope x rooms/areas x designs) + add-ons -> rules engine (eligibility, expiry, stacking priority) -> points -> tax/fees -> payment schedule.
2. **Checkout:** validate (availability, dates, price version, promos) -> capacity holds (15 min) -> create provider session -> redirect -> signed webhook -> order `CONFIRMED` with immutable quote snapshot -> receipt email -> holds converted to bookings. Failure/expiry releases holds.
3. **Gift:** purchase pays like any order; token emailed on send date; recipient redeems with address + date (capacity check) -> booking.
4. **Loyalty:** ledger entries only; EARN when staff mark order line `COMPLETED`; REVERSAL on refund.
5. **Config change:** admin creates new effective-dated version; quotes use version at quote time; orders keep their snapshot.

## Data model (logical, PostgreSQL)
customer, staff_user, home, preference, season_window, design, design_image, room_type, exterior_area, style, service_area, capacity, capacity_hold, package, tier, addon, price_book(version), discount_rule, loyalty_rule, loyalty_ledger, plan_line, cart, cart_line, gift, checkout_session, payment_event, order, order_line, change_request, specialty_request, handoff, assistant_session/message (redacted), audit_event (append-only), report views.

## Cross-cutting
- **Security:** JWT with short TTL + refresh rotation; separate realms/audiences; RBAC deny-by-default; Argon2id; rate limiting; CSRF-safe (bearer tokens, SameSite cookies if used); helmet-style headers and CSP; input validation (schema) on every endpoint; secrets from environment/secret manager; dependency audit in CI.
- **Privacy:** field-level encryption of address/phone/notes; log scrubbing; export/delete; data minimization in assistant prompts.
- **Observability:** structured JSON logs with request id; metrics (checkout success rate, webhook lag, quote latency, assistant handoff rate); alerts on webhook failures and payment/order mismatch.
- **Environments & rollback:** migrations are expand/contract; feature flags for assistant and gifts; release rollback = redeploy previous image, forward-only DB changes backward compatible one release.
- **Performance targets (assumed):** quote p95 < 500 ms; gallery p95 < 800 ms; assistant first token < 3 s.
- **Testing pyramid:** unit (engines, rules) > integration (API + DB, webhook) > component (React + axe) > few e2e (register -> plan -> checkout with provider test mode; responsive).

## Stack and commands (proposed, ADR-001)
Node 20 LTS, TypeScript, Fastify, Zod, PostgreSQL + migrations, Vitest, React 18 + Vite + React Router + React Query, Testing Library + axe, Playwright. Commands: `npm ci`, `npm run lint`, `npm run typecheck`, `npm test`, `npm run build`, `npm run e2e`.
