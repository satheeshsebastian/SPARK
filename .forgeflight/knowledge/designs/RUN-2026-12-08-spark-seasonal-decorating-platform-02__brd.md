# Business Requirement Document (BRD)
## SPARK — Seasonal Decorating Platform

**Document ID:** BRD-2026-12-08-spark-seasonal-decorating-platform
**Status:** Draft (pending confirm gate)
**Version:** 1.1 (rework after BMAD dialogue; supersedes the stack and policy assumptions of 1.0)
**Created:** 2026-12-08  **Last Updated:** 2026-12-08
**Run:** RUN-2026-12-08-spark-seasonal-decorating-platform-02 (supersedes -01)
**Inputs:** [requirement.md](requirement.md) (verbatim), [bmad-dialogue.md](bmad-dialogue.md) (15 human-answered questions, cited as BMAD-Q1..Q15), [assumptions.md](assumptions.md)

---

## Executive Summary
SPARK lets residential homeowners in the United States design, book and pay for seasonal home decorating (Fall, Spring, Christmas, Summer) for their own homes or as gifts. One business operates multiple state-based crews/franchise locations; each location owns its capacity, service areas and staff, and a central admin team sees everything. Customers use a responsive React web app and an Azure OpenAI assistant; staff manage catalog, pricing, bookings and refunds. Business value is measured by **revenue and bookings** (BMAD-Q15).

---

## 1. Business Case & Objectives

### Problem Statement
Seasonal decorating is arranged today through manual quoting. Customers cannot see designs, prices or availability for their address, and the business cannot manage designs, promotions, capacity and orders across locations in one place.

### Business Objectives
- OBJ-1: Customers can self-serve from design selection to paid, scheduled booking without staff involvement for standard (non-custom-quote) orders.
- OBJ-2: One central admin can configure catalog, pricing, discounts and loyalty for all locations, while each location manages only its own crews, capacity and bookings.
- OBJ-3: Pricing, discounts and loyalty statements are identical in storefront, cart and assistant (zero tolerance: AC-027).
- OBJ-4: No card data enters the platform (hosted provider checkout; BMAD-Q4).

### Success Metrics (BMAD-Q15: revenue and bookings only)
- SM-1: Gross revenue (confirmed orders, net of refunds), reported by location, season and date range.
- SM-2: Number of confirmed bookings, reported by location, season and date range.
- No other KPI (conversion, retention, NPS, assistant deflection) is a launch success metric. Operational telemetry (error rates, webhook lag) remains for engineering health only. Numeric targets for SM-1/SM-2 are not supplied: **open decision O-18**.

---

## 2. Scope Definition

### In Scope
Customer accounts, multiple homes, preferences, service availability by address; seasonal plan builder; design gallery; specialty requests with custom-quote flag; tiers, live pricing, stacked discounts up to a cap, tier-based loyalty; gifts; one cart; hosted-provider checkout with pay-in-full or installments; orders; staff-reviewed change/cancel requests; admin-only refunds; Azure OpenAI assistant with guardrails and handoff; location management with location-scoped staff roles; central administration; reports (revenue and bookings); accessible responsive React UI; security and privacy controls.

### Out of Scope (non-goals for launch)
- Business customers / commercial properties (BMAD-Q1: residential homeowners only).
- Customer-side tenant types or multiple customer account types (BMAD-Q9).
- Non-US addresses, currencies other than USD, languages other than English (BMAD-Q10).
- In-chat payments, anonymous assistant, native mobile apps, route optimization, physical decor inventory, third-party decorator marketplace.
- Per-franchise financial settlement or payout splitting (ASSUMPTION-019).
- Location-specific price books (ASSUMPTION-012).
- Customer-initiated self-service cancellation or refund (all are staff-reviewed requests; BMAD-Q6).
- Refund of sent gifts (BMAD-Q8).

### Constraints & Dependencies
- Technical (BMAD-Q13): C#/.NET API, React web app, SQL Server. (Replaces TypeScript/Node/PostgreSQL.)
- Technical (BMAD-Q14): Azure OpenAI for the assistant, behind a provider adapter.
- Business (BMAD-Q4): hosted checkout by a payment provider (Stripe Checkout, PayPal or Adyen; selection open, O-11).
- Business (BMAD-Q10): sales tax computed by an external tax service.
- External: payment provider, tax service, email provider, Azure OpenAI, object storage/CDN. All behind adapters; tests use fakes.
- Legal: multi-year/installment/auto-renew terms need Legal approval (O-6 residual).

---

## 3. Stakeholders & Users

### Stakeholders
| Role | Name | Responsibility |
|---|---|---|
| Business owner | Not provided (human who answered BMAD) | Approves scope at the confirm gate; owns business numbers |
| Product / Finance | Not provided | Prices, tiers, discount cap, points rates, refund policy |
| Operations (locations) | Not provided | Service areas, capacity, crews |
| Legal | Not provided | Terms for installments, auto-renew, gifts, privacy |
| Engineering | Not provided | Delivery on .NET/React/SQL Server |

### User Personas (BMAD-Q1, Q9)
| Persona | Description | Usage |
|---|---|---|
| Homeowner (customer) | US residential homeowner; single account type; may own several homes | Plans, buys, tracks orders, requests changes, uses assistant |
| Gift recipient | Receives a digital gift; no account required to redeem | Opens link, confirms address, picks a date |
| Location Crew Manager | Staff at one location | Capacity, bookings, order status for own location |
| Location Admin | Staff admin of one location | Crew manager abilities plus location staff, change-request review, specialty quotes, location-scoped refunds (ASSUMPTION-006) |
| Central Admin | Business-wide admin | Everything: locations, global catalog/pricing/discount/loyalty/gift config, audit, all-location views |

---

## 4. Functional Requirements
IDs FR-xx are traceable to ACs in [acceptance-criteria.md](../blueprint/acceptance-criteria.md). Terms: "location" = a franchise/crew location that owns service areas, capacity and staff.

### User Flows
1. **Plan and buy:** sign in -> choose home (serviceable check assigns a location) -> build plan -> pick tier/designs -> cart -> checkout -> choose pay-in-full or installments -> hosted payment page -> confirmed order and receipt.
2. **Gift:** buy package -> accept non-refundable gift terms -> recipient redeems (address inside a location's service area + date) -> booking.
3. **Change or cancel:** customer submits a request on an order -> staff of the order's location review and approve/deny -> customer notified; refunds happen only through an admin.
4. **Assistant:** chat -> recommendations/cart edits at customer direction -> secure checkout link; handoff to staff when needed.
5. **Location operations:** Central Admin creates location with service areas and capacity -> Location Admin adds crew managers -> crew manager manages bookings.

### Feature Details

#### FR-01 Accounts, homes, preferences (req area 1)
- Customer registers, verifies email, signs in, manages contact details, multiple homes, preferences. Single customer account type (BMAD-Q9).
- Rule: only US addresses accepted; a home is serviceable iff its postal code lies in exactly one active location service area (ASSUMPTION-005); the home then shows its next bookable date.

#### FR-02 Seasonal plans and design selection (req area 2)
- Four collections, multi-season/multi-year, interior/exterior/both per home and season, galleries with filters, design detail, specialty requests flagged "custom quote" with unconfirmed costs excluded from the payable total.

#### FR-03 Pricing, discounts, loyalty (req area 3; BMAD-Q11, Q12)
- Configurable tiers; price updates live. Discounts (first-time, multi-season, multi-year, multi-home, promo) have configurable eligibility and expiry.
- Rule FR-03.1: **all eligible, unexpired discounts stack; the total discount on a cart can never exceed a configurable cap** (placeholder 30% of eligible subtotal, ASSUMPTION-014). When the cap binds, reduction is applied in ascending rule priority and the cart shows each discount's actual savings plus a "cap applied" notice.
- Rule FR-03.2: **points earn rate depends on the line's service tier** (higher tier earns more; placeholder 1.0 / 1.5 / 2.0 points per $1 for Essential / Signature / Premium; 100 points = $5; all configurable, ASSUMPTION-013). Points accrue on completed eligible lines, are reversed on refund, restored if redeemed.

#### FR-04 Gifts, cart, checkout, payment (req area 4; BMAD-Q4, Q5, Q8, Q10)
- Gift: recipient email, message (<= 500 chars), send date. **Gifts are non-refundable once sent**; terms shown and accepted before purchase (FR-04.1). Before the send date a gift may be edited or cancelled only through a staff-reviewed request (ASSUMPTION-015).
- One cart, grouped by home or recipient. Itemized total with **sales tax from the tax service**, fees, discounts, points, in USD.
- Rule FR-04.2: at checkout the customer chooses **pay in full upfront or per-season/per-year installments**. Both totals and the schedule are shown before payment; installment plans store a schedule (due date, amount) that sums to the total.
- Rule FR-04.3: **auto-renew is opt-in** (default off), chosen at checkout, revocable by the customer at any time before the next charge; renewal terms shown before purchase.
- Rule FR-04.4: payment is by provider-hosted checkout; the order is `CONFIRMED` only from a verified, idempotent provider webhook; the platform never receives card data.

#### FR-05 Orders and change requests (BMAD-Q6, Q7)
- Customers view orders and status. **Every change or cancellation is a request** reviewed by staff of the order's location (Location Admin; Central Admin may also review). The order is unchanged until a request is approved. Approval by staff does not itself refund money.
- **Refunds are admin-only** (Location Admin for own location, Central Admin for all; ASSUMPTION-006, open decision O-17) and audited. Refunds reverse earned loyalty points. Refunding a sent gift is refused.

#### FR-06 Conversational assistant (req area 5; BMAD-Q14)
- Azure OpenAI via an adapter inside a server-side tool layer; same catalog, pricing, availability and loyalty services as the storefront; no payment/order/refund tools; card data redacted; handoff to staff of the relevant location.

#### FR-07 Admin and operations (req area 6; BMAD-Q2, Q3, Q9)
- Central Admin: locations, global seasons/windows, catalog, tiers, pricing, discount, loyalty and gift-term configuration, audit log, all-location data.
- Location Admin / Location Crew Manager: only their own location's capacity, service areas (read; edits by Location Admin within assigned postal codes, ASSUMPTION-011), bookings, specialty requests, change requests, order status.
- Reporting: **revenue and bookings** by location, season and date range (BMAD-Q15); existing reports (discount usage, gifts, loyalty) remain as supporting tables.

#### FR-08 Experience, security, privacy (req area 7)
- Responsive, accessible React app (WCAG 2.2 AA); separate customer/staff realms; roles Location Crew Manager, Location Admin, Central Admin; location scope enforced server-side; audit of price, promotion and refund changes.

### SPEC-IT Validation
| Check | Result |
|---|---|
| CLEAR (no subjective terms) | Fixed: "stack" now defined as sum of eligible discounts capped at a configured percentage; "secure" replaced by hosted checkout and no card data in requests/logs (AC-044) |
| EXECUTABLE (measurable) | Each FR maps to Given/When/Then ACs with a test level; performance targets numeric (section 5) |
| COMPLETE (edge/error paths) | Cap binding, tax-service outage, failed installment, location-overlap, cross-location access, sent-gift refund, webhook duplicate all have ACs |
| Remaining vague items | Business numbers (prices, cap, rates) are explicit placeholders; see assumptions.md and open-decisions.md |

---

## 5. Non-Functional Requirements

### Performance (assumed targets, ASSUMPTION-020)
- Price quote p95 < 500 ms; gallery p95 < 800 ms; assistant first token < 3 s; checkout validate p95 < 1.5 s excluding tax-service latency.
- Capacity: sized for up to 500 concurrent customer sessions at launch (placeholder; scale-out by stateless API).

### Security
- Authentication: customers by email + password (Argon2id/ASP.NET Core Identity hasher policy), short-lived JWT + refresh rotation; staff by separate realm with MFA (O-10).
- Authorization: role + location scope on every staff endpoint, deny by default; customers only their own data.
- Data protection: TLS; field-level encryption of address, phone, notes; secrets in a vault (Azure Key Vault assumed, ASSUMPTION-021); no PII/card data in logs; hosted payment only (PCI SAQ-A scope).
- Assistant: prompt-injection treated as data; card patterns redacted before model call; minimum necessary PII in prompts.

### Compliance
- US only (BMAD-Q10): state sales tax via tax service; CCPA treatment for California residents (retention and deletion, O-15). GDPR not in scope.

### Accessibility
- WCAG 2.2 AA; breakpoints 360/768/1280; keyboard operable; alt text required to publish a design.

---

## 6. Assumptions & Constraints
Full list with risk level, validation and impact: [assumptions.md](assumptions.md). Index: ASSUMPTION-001 anonymous browsing only; -002 gift recipient needs no account; -003 orders immutable except via approved request; -004 one time zone per location; -005 one location per address; -006 "admin" for refunds = Location Admin (own location) and Central Admin; -007 tax-service outage blocks checkout; -008 provider supports saved payment methods for installments; -009 failed installment = PAST_DUE + staff queue; -010 renewals priced at published renewal terms with notice; -011 location permission matrix; -012 global price book; -013 tier points placeholders; -014 discount cap placeholder; -015 gift expiry/edit rules; -016 staff MFA; -017 Azure OpenAI data terms; -018 metrics scope; -019 single merchant of record; -020 performance targets; -021 Azure hosting and .NET LTS.

Technical constraints (BMAD-Q13): C#/.NET (current LTS), ASP.NET Core Web API, Clean Architecture layering (Domain / Application / Infrastructure / API), EF Core with SQL Server migrations, xUnit tests, React 18 + Vite + TypeScript front end. Constructor injection, async/await end to end, input validation on every endpoint, no card data.

---

## 7. Risks & Mitigation
| Risk | Probability | Impact | Mitigation |
|---|---|---|---|
| Business numbers undecided (prices, cap, points rates, capacity) | High | High | Config-driven placeholders marked SAMPLE; open decisions tracked; launch blocked until approved |
| Cross-location data leakage | Med | High | Location scope in every query (global query filter), authorization tests per role and location (AC-070) |
| Discount stack exceeds cap or differs between channels | Med | High | Single engine, property tests, cart-vs-assistant parity (AC-027, AC-080) |
| Installment later charges fail or provider lacks saved-method support | Med | High | Validate provider capability before US-018/US-031; PAST_DUE workflow; provider choice gate (O-11) |
| Auto-renew consumer-protection exposure (state laws) | Med | High | Opt-in default off, explicit terms, notice, easy revoke; Legal review (O-6) |
| Payment webhook lost/duplicated | Med | High | Idempotent on provider event id; reconciliation job; alerts |
| Overbooking across concurrent checkouts | Med | High | Per-location capacity holds with SQL Server row/range locking (UPDLOCK) and 409 |
| Tax service outage or misclassification | Med | Med | Block checkout with retry message; cache rules not allowed; audit tax inputs |
| LLM hallucinated prices or prompt injection | Med | High | Tool layer only; quotes from engine; redaction; refusal tests |
| Ambiguity of "admin" for refunds across locations | Med | Med | Configurable permission matrix; confirm at gate (O-17) |
| Scope size (31 stories) slips | High | Med | Waves; parallel only for disjoint files/contracts |

---

## 8. Success Criteria & Acceptance
- SM-1 and SM-2 are reported accurately (AC-063, AC-085): revenue (net of refunds) and confirmed bookings per location, season and range reconcile to order and refund data.
- All acceptance criteria in [acceptance-criteria.md](../blueprint/acceptance-criteria.md) (AC-001..AC-087) pass in Probe with evidence; missing evidence is "not verified".
- Lens finds no open blocker/high finding on security, privacy, accessibility, location isolation.
- Launch is blocked until open decisions O-1..O-4, O-6, O-11, O-17, O-18 (business numbers, provider, refund-role confirmation, targets) are resolved or explicitly accepted by the business owner.

### BRD APPROVAL CHECKLIST (for the confirm gate)
- [x] All sections complete
- [x] Requirements CLEAR / EXECUTABLE / COMPLETE (SPEC-IT table above)
- [x] Assumptions documented with IDs
- [x] Stakeholders and users identified (names not supplied)
- [x] Success criteria measurable (targets pending O-18)
- [x] Risks identified with mitigation
- [ ] READY FOR STORY DECOMPOSITION: **awaiting the human at the confirm gate**
