# Blueprint — SPARK Seasonal Decorating Platform (RUN-2026-12-08-spark-seasonal-decorating-platform-01)

KB read: `kb context` returned no prior entries (empty knowledge base); nothing reused.

## 1. Scope
**In:** customer accounts, multiple homes, preferences, service-area availability; seasonal plan builder (Fall/Spring/Christmas/Summer, multi-season/year, interior/exterior/both); gallery and design detail; specialty requests with custom-quote flag; tiers, live pricing, discounts, loyalty ledger; gifts; single cart; checkout with hosted payment and webhook finalization; orders and change requests; AI assistant with guardrails and handoff; admin (catalog, seasons, pricing, rules, capacity, bookings, refunds, reports, audit); responsive accessible React app; security and privacy controls.
**Out (non-goals, launch):** native mobile apps; multi-currency/multi-language; marketplace of third-party decorators; staff scheduling/route optimization; inventory of physical decor; in-chat payments; anonymous assistant; automatic renewals (opt-in only, see ADR-012); custom quote pricing workflow beyond staff entering a quote amount.

Details: [system-design.md](system-design.md), [contracts/](contracts), [acceptance-criteria.md](acceptance-criteria.md) (68 ACs), [../epics/epics.md](../epics/epics.md), [../use-cases/use-cases.md](../use-cases/use-cases.md), [../stories/stories.md](../stories/stories.md), [story-plan](../stories/story-plan.md), [../designs](../designs), [../decisions/decisions.md](../decisions/decisions.md), [open-decisions.md](open-decisions.md).

## 2. Acceptance criteria
68 ACs (AC-001..AC-068) in Given/When/Then, one owning story each, a test level each: see [acceptance-criteria.md](acceptance-criteria.md). Registered in the run record against REQ-001 and linked to ADRs D-001..D-012.

## 3. Assumptions and risks
| Item | Likelihood | Impact | Mitigation |
|---|---|---|---|
| Business numbers (tiers, prices, discounts, points, capacity, policies) undecided | High | High | All config-driven with SAMPLE seed data; open decisions O-1..O-16 tracked; launch blocked until approved |
| Discount stacking complexity causes inconsistent totals | Med | High | Single engine, property-based unit tests, cart-vs-assistant parity test (AC-027) |
| Payment webhook lost/duplicated -> paid but no order | Med | High | Idempotent webhook on provider event id, reconciliation job, alert on mismatch |
| Overbooking during concurrent checkouts | Med | High | Capacity holds with row-level locking, 409 handling |
| LLM hallucinated prices/prompt injection/card data in chat | Med | High | Tool layer only; quotes from engine; redaction; refusal tests; no payment tools |
| PII exposure | Low | High | Field encryption, log scrubbing, RBAC tests, privacy review in Lens |
| Scope size (28 stories) slips | High | Med | Waves in story plan; parallel only where files/contracts disjoint |
| Multi-year terms legally sensitive | Med | High | Explicit acceptance, renewal opt-in, Legal review (O-6) |
| Accessibility regressions | Med | Med | Design-system components, axe tests in CI, keyboard e2e |
| Image rights/alt text for photography | Med | Low | Publish blocked without alt text; asset ownership decision O-14 |

## 4. Dependencies
Payment provider (test mode), email provider, LLM provider, object storage/CDN, PostgreSQL, tax approach (O-11), legal approvals for terms. All behind adapters so tests use fakes.

## 5. Sequenced backlog
28 stories in 11 build waves; authoritative table with owned files, contracts, deps and pages: [story-plan.md](../stories/story-plan.md). Summary: W1 foundation (US-001); W2 auth, gallery, UI foundation (US-002, 007, 027); W3 RBAC, homes; W4 preferences, availability, admin catalog, plan builder, privacy; W5 scope; W6 specialty, tiers/pricing; W7 discounts; W8 loyalty, cart, admin pricing; W9 personalization, gift purchase, assistant chat, checkout; W10 payments; W11 gift redemption, orders, assistant guardrails, staff ops, reports. Track per story: backend + frontend in one child instance (contract-first, so stories are vertical slices). Each story is a small reviewable slice tied to its ACs.

## 6. Test strategy
Per-AC level is in [acceptance-criteria.md](acceptance-criteria.md) (unit for engines, integration for API/DB/webhooks, component for React with axe, e2e for responsive and one purchase journey). Commands (proposed stack): `npm run lint`, `npm run typecheck`, `npm test`, `npm run build`, `npm run e2e`. Coverage policy: no existing threshold (greenfield) -> proposed: >= 80% line coverage on pricing, discount, loyalty, payments, checkout modules and >= 70% overall, measured from the first story; needs approval before enforcing. Payment tests use provider test mode/fakes; LLM tests use recorded fixtures plus guardrail unit tests.

## 7. Decisions
D-001..D-012 (ADR-001..012): see [../decisions/decisions.md](../decisions/decisions.md).

## 8. Contracts and migration
API contracts v1 (additive-only): platform, identity, catalog, pricing, cart-checkout, orders, assistant, admin under [contracts/](contracts). Error shape, pagination, money format and idempotency defined in platform contract. Data model logical in system-design.md. Migration: greenfield; expand/contract for all later changes; rollback of a release = redeploy prior image; destructive DB changes only after one backward-compatible release.
Observability: structured logs, request ids, metrics and alerts listed in system-design.md. Rollback and kill switches: feature flags for assistant, gifts and multi-year plans.

## 9. Parallelism verdict
Frontend/backend parallel? Yes **inside** a story is unnecessary: stories are vertical slices built by one child instance. Across stories: parallel only within the batches in story-plan.md (contracts agreed; owned file sets disjoint); everything else serialized. Contracts agreed: yes (this blueprint). 

## 10. UI
Page designs: [../designs](../designs) (00 design system through 08 admin operations); flows: plan -> cart -> checkout -> payment return -> order tracking; gift purchase -> redemption; assistant -> cart -> secure checkout; admin config -> publish. States, responsive breakpoints (360/768/1280) and accessibility are specified per page and verified by AC-064..AC-066 (plus AC-014, AC-055 alt text rules).

## Open business decisions
O-1..O-16 and design assumptions AS-1..AS-5: [open-decisions.md](open-decisions.md).
