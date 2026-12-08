# Blueprint — SPARK Seasonal Decorating Platform (RUN-2026-12-08-spark-seasonal-decorating-platform-01), rev. 2

Rev. 2 follows the BMAD brainstorming/clarification dialogue ([bmad-dialogue.md](../requirements/bmad-dialogue.md), 15 human answers, recorded in the run) and the confirm-gate "changes requested". BRD: [brd.md](../requirements/brd.md) (Document ID BRD-2026-12-08-spark-seasonal-decorating-platform). Assumptions: [assumptions.md](../requirements/assumptions.md).

KB read: `kb context` returned no prior entries; nothing reused.

## 1. Scope
**In:** customer accounts (single type, residential, US), multiple homes, preferences, service-area availability routed to a **location**; seasonal plan builder; gallery; specialty requests; tiers, live pricing, **stacked discounts up to a cap**, **tier-based loyalty**; gifts (**non-refundable once sent**); one cart; **hosted checkout with pay-in-full or installments and opt-in auto-renew**; **sales tax via a tax service**; orders; **staff-reviewed change/cancel requests**; **admin-only refunds**; **Azure OpenAI** assistant with guardrails and handoff; **locations with location-scoped staff roles (Location Crew Manager, Location Admin, Central Admin)**; admin config; reports with **revenue and bookings** headline; accessible responsive React app; security/privacy.
**Out:** native apps; business customers; non-US/non-USD/non-English; marketplace; staff scheduling/routing; physical inventory; in-chat payments; anonymous assistant; self-service cancellation/refund; per-franchise settlement; per-location price books; automatic renewal without opt-in.

Details: [system-design.md](system-design.md), [contracts/](contracts), [acceptance-criteria.md](acceptance-criteria.md) (87 ACs), [../epics/epics.md](../epics/epics.md) (9 epics), [../use-cases/use-cases.md](../use-cases/use-cases.md) (28), [../stories/stories.md](../stories/stories.md) (31), [../designs](../designs) (design system + 9 page specs), [../decisions/decisions.md](../decisions/decisions.md) (ADR-001..018), [open-decisions.md](open-decisions.md).

## 2. Acceptance criteria
87 ACs (AC-001..AC-087), Given/When/Then, one owning story each, a test level each. 19 are new (AC-069..087) and 22 are reworded (marked "rev"). See the acceptance-criteria file.

## 3. Assumptions and risks
Assumptions: ASSUMPTION-001..021 in [assumptions.md](../requirements/assumptions.md) (superseded rev. 1 assumptions removed there). Risks: BRD section 7 (top: undecided business numbers, cross-location leakage, installment/auto-renew legal exposure, provider saved-method support, discount cap parity, webhook loss, overbooking, tax outage, LLM misuse).

## 4. Dependencies
Payment provider (Stripe Checkout / PayPal / Adyen; saved-method support required, ASSUMPTION-008), tax service, email provider, Azure OpenAI, object storage/CDN, SQL Server, legal approvals. All behind ports/adapters (`IPaymentProvider`, `ITaxService`, `IChatModel`, `IEmailSender`) so tests use fakes.

## 5. Sequenced backlog
31 stories, build order in [../stories/stories.md](../stories/stories.md) (W1 foundation; W2 auth, gallery, UI; W3 RBAC; W4 homes, locations, preferences, admin catalog, privacy; W5 availability, plan builder; ... W10 payments; W11 installments, gift redemption, orders, guardrails, staff ops; W12 change-request review, reports). Vertical slices, one child instance per story.

## 6. Test strategy
Per-AC level in the AC file. Commands: `dotnet restore`, `dotnet format --verify-no-changes`, `dotnet build -warnaserror`, `dotnet test` (xUnit; unit + integration on SQL Server via Testcontainers or LocalDB); web `npm ci`, `npm run lint`, `npm run typecheck`, `npm test`, `npm run build`; `npm run e2e` (Playwright). Coverage: no existing threshold (greenfield) -> proposed >= 80% line coverage on pricing, discount, loyalty, payments, installments, checkout, authorization modules and >= 70% overall, from the first story; needs approval before enforcing. Payment, tax and Azure OpenAI use fakes/recordings; one provider sandbox smoke test before launch. Location isolation has a dedicated authorization test matrix (role x location x endpoint).

## 7. Decisions
ADR-001..018 in [../decisions/decisions.md](../decisions/decisions.md): rev. 2 changes ADR-001 (stack), 003, 004, 005, 012 and adds 013..018.

## 8. Contracts and migration
API v1 contracts (platform, identity, catalog, pricing, cart-checkout, orders, assistant, admin) updated for .NET/SQL Server conventions, location scoping, tier points, capped stacking, admin-only refunds, staff-reviewed requests, non-refundable gifts, installments. Rev. 1 had no shipped code, so removed fields (`policyOutcome`, `stackingGroup`, `stackable`) are not breaking. Migration: greenfield, EF Core expand/contract. Rollback: redeploy prior image; feature flags for assistant, gifts, installments/auto-renew.

## 9. Parallelism verdict
Stories are vertical slices (backend + frontend in one child). Parallel across stories only in disjoint-file batches. Contracts agreed in this blueprint, pending gate approval.

## 10. UI
Page designs 00-09 in [../designs](../designs): changed 01 (US address, serving location), 02 (tier points), 04 (payment option, installments, auto-renew, gift terms, tax outage, cap notice), 05 (request-only changes, installments), 07 (location switcher, roles, cap, tier rates), 08 (location scope, refund role, change-request queue, revenue/bookings headline); new 09 (locations and staff). Flows: plan -> cart -> checkout (pay option) -> payment return -> order tracking; gift (terms) -> redemption; change request -> staff review; admin config -> publish.

## 11. Run-record reconciliation (pending, needs a decision)
The ForgeFlight CLI is append-only for requirements, ACs, decisions, epics, use cases and stories (no amend/supersede command), and run.json must not be edited by hand. The record therefore still holds rev. 1 data: 68 ACs (AC-006 names the old Support role; AC-001 and the 28 stories' `files` use TypeScript/Node paths) and 28 stories. These docs are rev. 2. Until the record matches, `gate request` would hash a package whose human-readable docs and machine record disagree, so the gate has not been re-requested. Options: (a) authorize a new run (`init --scale app --mode gated`) and register rev. 2 content cleanly (recommended); (b) add an amend/supersede capability to the CLI, then amend in place; (c) accept add-only registration with a documented supersession table (stale TypeScript paths would remain in story ownership: not recommended).
