# Business Requirement Document (BRD)
## SPARK — Seasonal Decorating Platform (seasonal packages)

**Document ID:** BRD-SPARK-PACKAGES-v2.0
**Status:** Draft (pending confirm gate)
**Version:** 2.0 (clean rerun with the clarified PACKAGE model; replaces runs -01, -02, -03)
**Inputs:** [requirement.md](requirement.md) (clarified), [bmad-dialogue.md](bmad-dialogue.md) (21 human-answered questions, cited as BMAD-Q1..Q21; Q18..Q21 define packages), [assumptions.md](assumptions.md)

---

## Executive Summary
SPARK lets residential homeowners in the United States choose, book and pay for **seasonal decorating packages** (Fall, Spring, Christmas, Summer) for their own homes or as gifts. A package (for example "Fall Cozy Home") is a predefined bundle of catalog items with quantities, split into an **Interior part** and an **Exterior part**. Customers take interior only, exterior only, or both; interior includes N rooms by default and extra rooms are priced per room; service tiers (Essential, Signature, Premium) change item quantity and quality; add-ons are optional extra items. One business operates multiple state-based crews/locations; a central admin manages the catalog of items and packages, pricing, discounts and loyalty. Business value is measured by **revenue and bookings** (BMAD-Q15).

---

## 1. Business Case & Objectives

### Problem Statement
Seasonal decorating is arranged by manual quoting. Customers cannot see what a seasonal offer contains, what it costs for their rooms and exterior areas, or whether the business serves their address. The business cannot manage packages, items, tiers, promotions, capacity and orders across locations in one place.

### Business Objectives
- OBJ-1: A customer self-serves from package selection to a paid, scheduled booking without staff involvement for standard (non-custom-quote) orders.
- OBJ-2: Central admin manages catalog items, packages (parts, items, default rooms, extra-room price, tiers, add-ons, season windows, publish/retire), pricing, discounts and loyalty for all locations; each location manages only its own crews, capacity and bookings.
- OBJ-3: A package selection costs the same in the storefront, cart and chat assistant (AC-048, AC-082).
- OBJ-4: A confirmed order keeps exactly what the customer bought; later catalog or price edits never change it (AC-073, AC-074).
- OBJ-5: No card data enters the platform (hosted provider checkout; AC-071).

### Success Metrics (BMAD-Q15: revenue and bookings only)
- SM-1: Gross revenue (confirmed orders, net of refunds) by location, season, package and date range (AC-095..AC-097).
- SM-2: Confirmed bookings by location, season, package and date range.
- Numeric targets are not supplied: **open decision O-18**.

---

## 2. Scope Definition

### In Scope
Customer accounts, homes, preferences, service availability; **package catalog and gallery with interior/exterior contents and quantities per tier**; seasonal plan builder; **package configuration (interior/exterior/both, room count and types, exterior areas, tier, add-ons)**; specialty requests with custom-quote flag; stackable discounts up to a cap; tier-based loyalty; gifts of packages; one cart; hosted checkout with pay-in-full or installments and opt-in auto-renew; orders with immutable package snapshot; staff-reviewed change/cancel; admin-only refunds; Azure OpenAI assistant with guardrails and hand-off; locations, crews and location-scoped roles; **admin management of items, packages, tiers, room types, areas, add-ons, season windows**; reports (revenue and bookings, including by package); accessible, mobile-first UI.

### Out of Scope (non-goals for launch)
- Business or commercial customers (BMAD-Q1); multiple customer account types (BMAD-Q9).
- Non-US addresses, currencies other than USD, languages other than English (BMAD-Q10).
- Fully free-form (non-package) decor sales, physical inventory management, route optimization, in-chat payments, native apps, decorator marketplace.
- Per-location price books (ASSUMPTION-012); per-franchise settlement (ASSUMPTION-019).
- Customer-initiated self-service cancellation or refund (BMAD-Q6); refund of sent gifts (BMAD-Q8).

### Constraints & Dependencies
- Technical (BMAD-Q13): C#/.NET API, React web app, SQL Server. Azure OpenAI behind an adapter (BMAD-Q14). Hosted checkout by a payment provider (BMAD-Q4; provider open, O-11). Sales tax by an external tax service (BMAD-Q10).
- Business: package contents and prices are **placeholders** until the owner supplies the real catalog (O-22).
- Legal: installment, auto-renew and gift terms need Legal approval (O-6).

---

## 3. Stakeholders & Users

### Stakeholders
| Role | Name | Responsibility |
|---|---|---|
| Business owner | SPARK business owner (human who answered BMAD) | Approves scope at the confirm gate; owns the package catalog and prices |
| Product / Finance | Not provided | Tier rules, discount cap, points rates, refund policy |
| Operations (locations) | Not provided | Service areas, capacity, crews |
| Legal | Not provided | Terms for installments, auto-renew, gifts, privacy |
| Engineering | Not provided | Delivery on .NET / React / SQL Server |

### User Personas (BMAD-Q1, Q9)
| Persona | Description | Usage |
|---|---|---|
| Homeowner (customer) | US residential homeowner, one account type, may own several homes | Browses packages, configures, buys, tracks, requests changes, uses assistant |
| Gift recipient | Receives a gifted package; no account required to redeem | Confirms address, picks a date |
| Location Crew Manager | Staff at one location | Capacity, bookings, order status for own location |
| Location Admin | Admin of one location | Crew manager abilities plus location staff, change-request review, quotes, location-scoped refunds (ASSUMPTION-006) |
| Central Admin | Business-wide admin | Items, packages, tiers, add-ons, seasons, pricing, discounts, loyalty, locations, audit, all-location reports |

---

## 4. Functional Requirements
FR-xx are traceable to ACs in [acceptance-criteria.md](../blueprint/acceptance-criteria.md) (AC-001..AC-112) and stories in [stories.md](../stories/stories.md).

### User Flows
1. **Plan and buy:** sign in -> choose home (availability check) -> browse packages -> open a package (interior/exterior contents and quantities per tier) -> choose interior, exterior or both -> rooms and room types -> tier -> add-ons -> live price -> cart -> checkout -> pay in full or installments -> hosted payment -> confirmed order with package snapshot.
2. **Gift:** pick package, parts, tier -> accept non-refundable terms -> recipient redeems (address in a service area + date) -> booking.
3. **Change or cancel:** customer submits a request -> location staff review -> refunds only by an admin.
4. **Assistant:** chat recommends and prices packages and edits the cart selection with the same rules -> secure checkout link; hand-off to staff.
5. **Catalog administration:** admin creates catalog items -> defines tiers, room types, areas, add-ons -> builds a package (parts, items and quantities per tier, default rooms, extra-room price, part prices) -> sets season window -> publishes (later retires).

### Feature Details

#### FR-01 Accounts, homes, preferences (AC-002..AC-010)
Register, sign in, contact details, multiple homes, preferences (room types, styles, colors, requests). Only US addresses; a home is serviceable iff its postal code is in exactly one active location service area (ASSUMPTION-005).

#### FR-02 Package catalog and gallery (AC-028..AC-034)
- Four collections; published packages inside their season window are listed. Gallery filters by season, room type, exterior area, style. Package detail shows both parts, every item with quantity per tier, applicable tiers, add-ons, restrictions.
- Book one season or combine seasons across years and homes in a plan (AC-032, AC-033); only eligible, published packages can be picked (AC-034).

#### FR-03 Package configuration (BMAD-Q19, Q20, Q21; AC-035..AC-045)
- Rule FR-03.1: **interior only, exterior only, or both** per home and season; at least one part is required (AC-035).
- Rule FR-03.2: Interior includes **N rooms by default** (sample 3); the customer chooses room types; each **additional room** adds the extra-room price for the tier; the room count cannot go below N (AC-036..AC-038, O-23).
- Rule FR-03.3: Exterior is made of areas (entryway, porch, yard, ...) each with included items; optional areas may carry their own price (AC-039).
- Rule FR-03.4: tiers change **item quantity and quality**; Essential/Signature/Premium inclusions are shown (AC-040). Add-ons are optional extra catalog items (AC-041).
- Rule FR-03.5: **price = selected part tier prices (Interior incl. default rooms, Exterior) + extra rooms x extra-room price + add-ons**, calculated on the server and shown live (AC-042, AC-043).
- Specialty requests are flagged custom quote; unconfirmed cost excluded from the payable total (AC-044, AC-045).

#### FR-04 Discounts and loyalty (BMAD-Q11, Q12; AC-046..AC-054)
All eligible, unexpired discounts stack up to a configurable cap (placeholder 30% of eligible subtotal; ASSUMPTION-014); each discount's savings shown (AC-046..AC-049). Points earn rate depends on the line's service tier (AC-054); points reversed on refund (AC-052).

#### FR-05 Gifts, cart, checkout, payment (BMAD-Q4, Q5, Q8, Q10; AC-057..AC-076, AC-109..AC-112)
- One cart grouped by home or recipient; each line shows package, parts, rooms, tier, add-ons and price (AC-057..AC-061). Gifts are non-refundable once sent (AC-062, AC-063, AC-093).
- Checkout validates availability, pricing and tax (tax service), pay in full or installments, opt-in auto-renew (AC-064..AC-068, AC-109..AC-112). Order is confirmed only by a signed webhook (AC-069); **package contents and prices are snapshotted into the order and never altered by catalog changes** (AC-073, AC-074, AC-088).

#### FR-06 Orders and change requests (BMAD-Q6, Q7; AC-077..AC-079, AC-107, AC-108)
Order history and detail show the package snapshot. Every change or cancel is a staff-reviewed request. **Refunds are admin-only** (AC-006, AC-092).

#### FR-07 Assistant (BMAD-Q14; AC-080..AC-086)
Azure OpenAI through a server-side tool layer: recommends, prices and edits package selections with the same rules (AC-082); cannot pay or refund (AC-083); redacts card data (AC-084); hands off to staff (AC-085).

#### FR-08 Administration of the package catalog (AC-014..AC-027)
Central Admin manages catalog items, tiers, room types, exterior areas, add-ons, packages (parts, items and quantities per tier, default rooms, extra-room price, part prices), season windows, publish/retire (AC-020..AC-026). Retiring never changes confirmed orders (AC-026).

#### FR-09 Operations, locations and reports (BMAD-Q2, Q3, Q9, Q15; AC-011..AC-013, AC-087..AC-097, AC-106)
Locations, service areas, capacity, location-scoped staff, bookings, quotes, refund; reports of revenue and bookings including **by package, part and tier** (AC-097).

#### FR-10 Experience, security, privacy (AC-098..AC-103)
Mobile-first responsive warm festive premium UI with a seasonal accent per collection (BMAD-Q16, Q17; AC-098..AC-101); WCAG 2.2 AA; encrypted personal data; export/delete (AC-102, AC-103).

### SPEC-IT Validation
| Check | Result |
|---|---|
| CLEAR | "Package", "part", "default rooms", "extra room", "tier", "add-on", "snapshot" are defined in system-design.md and each rule above is measurable. No subjective terms remain without a number or rule. |
| EXECUTABLE | Every FR maps to Given/When/Then ACs; the price formula is explicit (AC-043); performance targets are numeric (section 5). |
| COMPLETE | Edge and error paths have ACs: retired package in cart (AC-061), room count below N (AC-038), cap binding (AC-049), tax outage (AC-067), failed payment (AC-070), sent-gift refund (AC-093), retiring an item still used by a package (AC-016), publishing without all part/tier prices (AC-025). |
| Remaining vague items | Package contents/prices, N, extra-room price per tier, optional-area pricing, whether rooms may drop below N: placeholders and open decisions O-22, O-23 (see open-decisions.md). |

---

## 5. Non-Functional Requirements

### Performance (ASSUMPTION-020)
Price quote p95 < 500 ms; package catalog/gallery p95 < 800 ms; package detail with all tier quantities p95 < 800 ms; assistant first token < 3 s; checkout validate p95 < 1.5 s excluding tax latency; 500 concurrent sessions at launch.

### Security
Customer and staff realms; staff MFA (O-10); role + location scope on every staff endpoint, deny by default; TLS; field-level encryption of address/phone/notes; secrets in a vault (ASSUMPTION-021); no PII or card data in logs; hosted payments only (PCI SAQ-A); assistant treats user text as data and redacts card patterns.

### Compliance
US only: state sales tax via tax service; CCPA treatment for California residents (O-15).

### Accessibility
WCAG 2.2 AA; breakpoints 360/768/1280; keyboard-operable room stepper, part toggle and tier selector; alt text required to publish a package image (AC-100).

---

## 6. Assumptions & Constraints
Full list with risk, validation and impact: [assumptions.md](assumptions.md). Index: ASSUMPTION-001..021 carry over from rev. 2; **new for packages: ASSUMPTION-022** package contents/prices are placeholders; **-023** exactly two parts per package, each optional per order; **-024** room count may not drop below N; **-025** per-part, per-tier prices are stored explicitly (no multiplier); **-026** exterior areas can be optional with their own price; **-027** a confirmed order stores an immutable snapshot; **-028** one package per plan line per home and season.

Technical constraints (BMAD-Q13): C#/.NET current LTS, ASP.NET Core Web API, Clean Architecture (Domain / Application / Infrastructure / API), EF Core with SQL Server migrations, xUnit, React 18 + Vite + TypeScript.

---

## 7. Risks & Mitigation
| Risk | Probability | Impact | Mitigation |
|---|---|---|---|
| Real package contents and prices not supplied | High | High | Config-driven placeholders marked SAMPLE; O-22 blocks launch |
| Catalog edits altering confirmed orders | Med | High | Immutable order snapshot, versioned config, tests AC-073/074/088 |
| Package price differs between channels | Med | High | One pricing engine; parity tests AC-048, AC-082 |
| Admin publishes an incomplete package (missing part/tier prices or items) | Med | Med | Publish validation AC-025; draft state |
| Room rules ambiguous (below N, maximum rooms, optional areas) | Med | Med | Rules are data (default N, max rooms); O-23 |
| Cross-location data leakage | Med | High | Location scope in queries; authorization tests AC-012 |
| Installment/auto-renew legal exposure | Med | High | Opt-in default off, Legal review (O-6) |
| Webhook duplicates/loss; overbooking | Med | High | Idempotent webhook (AC-069); capacity holds with SQL Server locking (AC-090) |
| LLM hallucinated prices or injection | Med | High | Tool layer only; prices from engine; redaction |
| Scope size (34 stories) slips | High | Med | Dependency waves; parallel only for disjoint files |

---

## 8. Success Criteria & Acceptance
- SM-1 and SM-2 reconcile to orders and refunds, per package as well (AC-095..AC-097).
- All 112 acceptance criteria pass in Probe with evidence; missing evidence is "not verified".
- Lens finds no open blocker/high finding on security, privacy, accessibility, location isolation or order snapshot integrity.
- Launch is blocked until O-1..O-4, O-6, O-11, O-17, O-18, O-22 and O-23 are resolved or explicitly accepted by the business owner.

### BRD APPROVAL CHECKLIST (for the confirm gate)
- [x] All sections complete
- [x] Requirements CLEAR / EXECUTABLE / COMPLETE (SPEC-IT table above)
- [x] Assumptions documented with IDs
- [x] Stakeholders and users identified (names partly not supplied)
- [x] Success criteria measurable (targets pending O-18)
- [x] Risks identified with mitigation
- [ ] READY FOR STORY DECOMPOSITION: **awaiting the human at the confirm gate**

---

## 9. Appendix: Package model glossary
- **CatalogItem**: a thing the crew installs (wreath, garland, string lights, centerpiece, pumpkins, pillows). Has SKU, category, unit.
- **Package**: a seasonal bundle in one collection; lifecycle DRAFT -> PUBLISHED -> RETIRED; has an Interior part and an Exterior part.
- **PackagePart**: Interior or Exterior. Interior has default room count N, an extra-room price per tier and per-room-type items. Exterior has areas (entryway, porch, yard).
- **PackageItem**: a CatalogItem included in a part and scope (room type or area) with a quantity per tier.
- **Tier**: Essential, Signature, Premium; changes quantity and quality; sets the part prices and loyalty earn rate.
- **AddOn**: optional extra CatalogItem with price and maximum quantity, allowed for chosen packages.
- **Snapshot**: immutable copy of package selection, items, quantities, prices, discounts and tax stored with the confirmed order.
