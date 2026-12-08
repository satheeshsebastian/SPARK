# Blueprint — SPARK Seasonal Decorating Platform (RUN-2026-12-08-spark-seasonal-decorating-platform-03), rev. 2

Run -03 supersedes runs -01 and -02 (-02 lacked the HTML UX design and screen-linked stories; see section 11 and the UX section below). Rev. 2 follows the BMAD brainstorming/clarification dialogue ([bmad-dialogue.md](../requirements/bmad-dialogue.md), 15 human answers, recorded in run -02) and the confirm-gate "changes requested" of run -01. BRD: [brd.md](../requirements/brd.md) (Document ID BRD-2026-12-08-spark-seasonal-decorating-platform). Assumptions: [assumptions.md](../requirements/assumptions.md).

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
31 stories, build order computed by `story plan` ([../stories/story-plan.md](../stories/story-plan.md)): W1 foundation (US-001); W2 auth, gallery, UI foundation; W3 RBAC, homes; W4 preferences, locations, plan builder, admin catalog, privacy; W5 scope configuration, availability; W6 specialty requests, tiers/pricing; W7 discount engine; W8 loyalty, cart, admin pricing; W9 gifts, assistant chat, personalized home, checkout validation; W10 payment/order finalization; W11 gift redemption, orders, assistant guardrails, staff operations, reports, installments; W12 change-request review and location staff. Vertical slices, one child instance per story.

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

## 11. Run-record reconciliation (resolved by supersession)
The ForgeFlight CLI is append-only (no amend/supersede), and run -01 held rev. 1 data (68 ACs, 28 stories, TypeScript/Node file paths, old role names). The human authorized option (a): a fresh gated, app-scale run, **RUN-2026-12-08-spark-seasonal-decorating-platform-03**, into which rev. 2 was registered cleanly: 1 requirement, 87 ACs, 18 decisions (D-001..D-018 = ADR-001..018), 9 epics, 28 use cases, 31 stories (.NET / React / SQL Server file ownership, no TypeScript API paths) and the 15 BMAD answers. The run record is generated from these documents (counts match). Run -01 was closed as superseded (blocked with a "superseded" blocker; its knowledge-base entries are historical and not authoritative). Rev. 1 content is not to be reused.

Not part of the record (by design): the CLI hashes the story spec (epics, use cases, stories, files, contracts, deps, pages) and the AC text, and the approval covers the blueprint, contracts, story plan and wireframe files by SHA-256; any later edit invalidates the gate.

## 12. UX design (rev. 3)

The clickable HTML prototype [../designs/prototype/index.html](../designs/prototype/index.html) with [screens.json](../designs/prototype/screens.json) is the visual and flow source of truth (ADR-019): 55 screens (customer storefront, plan builder, gallery, cart, checkout/hosted payment hand-off, installments, gifts, orders/change requests, account/loyalty, assistant, admin/staff, sign-in, error/empty/loading states, design system), 24 journeys (J-01..J-15 customer, J-A1..J-A9 admin), 142 flow edges. Look: warm, festive, premium with seasonal accent themes (BMAD-Q16); mobile-first and responsive (BMAD-Q17); accessible and offline (no CDN). Every story links its SCR ids (see [stories.md](../stories/stories.md) screen mapping) and owns the React components that implement them. The markdown wireframes in docs/designs/00-09 are retained as written specs, superseded for visuals.