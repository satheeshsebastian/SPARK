# Blueprint — SPARK Seasonal Decorating Platform (package model)

Run: see the run record (`.forgeflight/runs/`). Mode: gated, scale: app, UI: yes. Inputs: [requirement.md](../requirements/requirement.md), [bmad-dialogue.md](../requirements/bmad-dialogue.md) (Q1..Q21), [brd.md](../requirements/brd.md), [assumptions.md](../requirements/assumptions.md).

## Scope
Build a responsive web platform (C#/.NET API + React + SQL Server) where residential US customers pick **seasonal packages** (Fall, Spring, Christmas, Summer), choose interior, exterior or both, rooms, tier and add-ons, check out with hosted payment, and where staff run catalog, pricing, locations, bookings, change review, refunds and reports. Out of scope: see BRD section 2.

## What changed because of the package model
| Area | Before (rev. 2, design-based) | Now (packages) |
|---|---|---|
| Sold unit | Designs priced per room/area | Predefined packages (bundles of catalog items with quantities) |
| Structure | Rooms and areas picked individually | Interior part (N default rooms) + Exterior part (areas), each with items, each priced |
| Customer choice | Scope per room | Interior only / exterior only / both; room count and types; tier; add-ons |
| Pricing | per-room/area price x tier | part price per tier + extra rooms x extra-room price + add-ons (ADR-002, ADR-024) |
| Admin | Designs, tiers | Items, packages (parts, items per tier, default rooms, extra-room price), tiers, room types, areas, add-ons, windows, publish/retire (new epic EP-010, UC-030..032) |
| Orders | Quote snapshot | Package snapshot with items and quantities, immutable (ADR-022) |
| Reports | Revenue and bookings | Plus by package, part, tier (UC-033) |
| Assistant | Recommends designs | Recommends, prices and edits packages with the same rules |

## Epics, use cases, stories
10 epics, 33 use cases, 34 stories, 112 acceptance criteria. See [epics](../epics/epics.md), [use cases](../use-cases/use-cases.md), [stories](../stories/stories.md), [story plan](../stories/story-plan.md), [acceptance criteria](acceptance-criteria.md).

## UX design (HTML prototype)
`docs/designs/prototype/` (62 screens, 23 journeys, `screens.json`, `index.html` flow map, `design-system.html`, `tokens.css`): warm, festive, premium, seasonal accent per collection, mobile-first, accessible, offline. Package screens: catalog, gallery, package detail (interior/exterior contents and quantities per tier, room-count stepper with extra-room price, part toggle, tier selector, add-ons), plan builder, configurator, cart grouped by home/recipient, order detail with snapshot, admin items/packages/tiers/add-ons, reports by package. Every UI story links its screens; every screen is linked by a story (ADR-019).

## Architecture and decisions
[system-design.md](system-design.md) (package data model, room rules, flows), [decisions](../decisions/decisions.md) (ADR-001..024), [contracts](contracts/). New decisions: ADR-020 package model, ADR-021 room rules, ADR-022 order snapshot, ADR-023 package lifecycle, ADR-024 per-part/per-tier pricing.

## Build order (waves)
Platform and UI foundation -> identity/roles -> profile/prefs/locations -> catalog items, tiers, packages, seasons -> browse and plan -> package configuration, tiers/add-ons, specialty -> discounts, loyalty, availability -> cart, gift -> checkout, payment (snapshot), installments -> orders, redeem -> assistant -> pricing admin, ops, reports, staff, privacy, home. Parallel only for stories with disjoint files and contracts.

## Test strategy
Unit: pricing formula, room rules (below N, above max), discount cap, snapshot builder, tier points order. Integration (API + SQL Server): publish validation, snapshot immutability after catalog edits, webhook idempotency, location isolation. Component (React + axe): configurator keyboard flow, part toggle, stepper, cart grouping. E2E: browse -> configure -> pay (fake provider) -> order snapshot; admin publishes a package.

## Risks and open decisions
See BRD section 7 and [open-decisions.md](open-decisions.md). Key: **O-22** real package catalog and prices (placeholders used), **O-23** room/area rules, O-17 refund roles, O-18 targets, O-11 payment provider, O-6 Legal terms.

## Out-of-scope guardrails
No pushing, publishing or deploying. Forge is refused until the confirm gate is approved by a human.
