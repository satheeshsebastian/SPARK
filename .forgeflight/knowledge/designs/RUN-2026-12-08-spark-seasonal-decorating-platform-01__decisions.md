# Architecture decisions (ADR-lite) — RUN-2026-12-08-spark-seasonal-decorating-platform-01

Registered in the run record as D-001..D-012 (ADR-00N = D-00N).

| ID | Decision | Rationale | Alternatives considered |
|---|---|---|---|
| ADR-001 | TypeScript/Node REST API (`src/api`), React + Vite SPA (`src/web`), PostgreSQL, OpenAPI-first contracts | User mandates React; one language end to end; relational fit for orders, ledger, capacity | .NET API; GraphQL; microservices (rejected: overhead at launch) |
| ADR-002 | One server-side pricing + discount engine; rules are data; order stores immutable quote snapshot | Same totals in storefront and assistant (AC-027); orders safe from catalog edits | Client-side pricing (rejected, tamperable); per-channel logic |
| ADR-003 | Provider-hosted checkout; order finalized only by signed webhook | Keeps card data out of scope (PCI SAQ-A); matches "finalize only after payment confirmed" | Embedded card fields (higher PCI scope) |
| ADR-004 | Assistant = server tool layer over domain services; no payment/order-create tools; guardrails and redaction | Prevents bypass of checkout, card capture, price drift | Free-form LLM with DB access |
| ADR-005 | Separate customer/staff realms, RBAC (admin, operations, support), deny by default, append-only audit | Requirement 7 separation and change recording | Single user table with flag |
| ADR-006 | Effective-dated, versioned config; orders pin versions | "Updates must not silently change confirmed orders" | Mutable config + recompute |
| ADR-007 | Loyalty append-only ledger, derived balance | Auditable earn/redeem/reversal | Balance column |
| ADR-008 | Service areas + per-area/date capacity + time-boxed holds | Prevent overbooking during checkout | Optimistic check at payment only |
| ADR-009 | Single-use hashed expiring gift tokens by email | Secure digital gifting without recipient account | Gift codes typed manually |
| ADR-010 | WCAG 2.2 AA; breakpoints 360/768/1280; accessible design-system components | Requirement 7 | Per-page ad hoc |
| ADR-011 | TLS, field-level encryption, log scrubbing, export/delete, least privilege | Requirement 7 privacy | Disk-level encryption only |
| ADR-012 | Multi-year: payment schedule + explicit renewal opt-in; auto-renew off by default (pending business policy) | Clear terms before purchase; consumer-protection safe default | Default auto-renew |
