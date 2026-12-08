# Architecture decisions (ADR-lite) — rev. 2 after BMAD dialogue

Run-record decisions D-001..D-018 (D-00N = ADR-00N) in run -02 carry the rev. 2 text below (the superseded run -01 held rev. 1 D-001..D-012). Rev. 2 **changed ADR-001, 003, 004, 005, 012** and added ADR-013..018.

| ID | Decision | Rationale | Alternatives considered | Status |
|---|---|---|---|---|
| ADR-001 | **C#/.NET API (ASP.NET Core Web API, current LTS) under `src/api`, React 18 + Vite + TypeScript SPA under `src/web`, SQL Server (EF Core migrations), OpenAPI-first contracts** (BMAD-Q13) | Human decision; team stack; relational fit for orders, ledger, capacity | TypeScript/Node/PostgreSQL (superseded) | **Changed** |
| ADR-002 | One server-side pricing + discount engine; rules are data; order stores immutable quote snapshot | Same totals in storefront and assistant (AC-027); orders safe from catalog edits | Client-side pricing | Kept |
| ADR-003 | Provider-hosted checkout (Stripe Checkout / PayPal / Adyen behind `IPaymentProvider`); order finalized only by signed webhook; tax via `ITaxService` adapter (BMAD-Q4, Q10) | Keeps card data out of scope (PCI SAQ-A) | Embedded card fields | **Refined** |
| ADR-004 | Assistant = server tool layer over domain services using **Azure OpenAI** behind `IChatModel` adapter; no payment/order/refund tools; guardrails and redaction (BMAD-Q14) | Prevents bypass of checkout, card capture, price drift | Free-form LLM with DB access | **Refined** |
| ADR-005 | Separate customer/staff realms; staff roles **Location Crew Manager, Location Admin, Central Admin**; permissions are role + location scope, deny by default, append-only audit (BMAD-Q9) | Requirement 7 plus multi-location isolation | Old roles admin/operations/support | **Changed** |
| ADR-006 | Effective-dated, versioned config; orders pin versions | "Updates must not silently change confirmed orders" | Mutable config | Kept |
| ADR-007 | Loyalty append-only ledger, derived balance; **earn rate chosen by service tier** (BMAD-Q11) | Auditable earn/redeem/reversal | Balance column; flat rate | Refined |
| ADR-008 | Service areas belong to a location; per-location/area/date capacity; time-boxed holds using SQL Server UPDLOCK/serializable range locks | Prevent overbooking per crew | Optimistic check at payment only | Refined |
| ADR-009 | Single-use hashed expiring gift tokens by email; **gifts non-refundable once sent** (BMAD-Q8) | Secure gifting; clear terms | Manual codes | Refined |
| ADR-010 | WCAG 2.2 AA; breakpoints 360/768/1280 | Requirement 7 | Ad hoc | Kept |
| ADR-011 | TLS, field-level encryption (ASP.NET Core Data Protection / Always Encrypted columns), log scrubbing, export/delete, least privilege | Requirement 7 privacy | Disk-level only | Refined |
| ADR-012 | **Customer chooses pay-in-full or installments (per season or per year); auto-renew strictly opt-in, default off** (BMAD-Q5) | Clear terms before purchase | Default auto-renew; installments only | **Changed** |
| ADR-013 | **Location is a first-class tenant-like scope**: `location_id` on service area, capacity, staff assignment, booking, order line; all staff queries filtered by the caller's location claims unless Central Admin (BMAD-Q2, Q3) | Isolation and central visibility | Separate deployments per location | New |
| ADR-014 | **Change/cancel = request aggregate** with states OPEN -> APPROVED/DENIED -> (APPLIED); no automatic cancellation or refund (BMAD-Q6) | Staff control over business policy | Rule-based self-service cancellation | New |
| ADR-015 | **Refund permission is an admin-only, configurable permission** (`refund.issue`) held by Location Admin (own location) and Central Admin pending O-17; Crew Manager never (BMAD-Q7) | Financial control | Support/ops refunds | New |
| ADR-016 | **Discounts: all eligible stack, then a global cap**; reduction deterministic by priority (BMAD-Q12) | Predictable totals shared by cart and assistant | Exclusive groups (superseded) | New |
| ADR-017 | **US-only, USD-only, English-only** at the data layer (country fixed `US`, `Money` fixed USD) but money stored as minor units + currency code for future-proofing (BMAD-Q10) | Scope; low cost to keep code | Multi-currency now | New |
| ADR-018 | **Clean Architecture for the API**: Domain, Application (use cases, ports), Infrastructure (EF Core, adapters), Api (controllers/minimal APIs); constructor injection, async end to end, FluentValidation, xUnit + integration tests on SQL Server (Testcontainers or LocalDB) | Maintainability and testability | Transaction-script controllers | New |


## ADR-019 HTML prototype as the visual and flow source of truth (run -03)

Decision: `docs/designs/prototype/` (55 screens, 24 journeys, index.html flow map) is the source for the React UI. Look: warm, festive, premium home-lifestyle with seasonal accent colors per collection (Fall/Spring/Christmas/Summer) (BMAD-Q16). Mobile-first, fully responsive for phone/tablet/desktop (BMAD-Q17). Accessible: landmarks, labels, focus, alt text; inline SVG/CSS art, no CDN. Stories link SCR ids. Markdown wireframes 00-09 are retained as specs only. Runs -01 and -02 are superseded.
