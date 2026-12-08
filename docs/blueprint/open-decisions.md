# Open business decisions and assumptions (package model)

Source of truth for assumptions: [../requirements/assumptions.md](../requirements/assumptions.md). Dialogue: [../requirements/bmad-dialogue.md](../requirements/bmad-dialogue.md).
All remaining items are launch-blocking business inputs implemented as **configuration with placeholder seed values**; none is hard-coded.

## Closed by the human (BMAD dialogue)
| ID | Was | Decision | BMAD |
|---|---|---|---|
| New | What is sold | Predefined seasonal packages with set contents; customer picks a package and adjusts room count and add-ons | Q18 |
| New | Interior vs exterior | Each package has an Interior part and an Exterior part with included items; interior only, exterior only or both, priced per part | Q19 |
| New | Rooms | N rooms included by default (e.g. 3); extra rooms priced per additional room; customer chooses room types | Q20 |
| New | Items | Catalog items with quantities; package lists included items; tiers change quantity/quality; add-ons are optional extra items | Q21 |
| O-3 (model) | Discount stacking | All eligible discounts stack up to a configurable cap (value open) | Q12 |
| O-4 (model) | Points | Tier-based earning (values open) | Q11 |
| O-5 (part) | Gift refund | Non-refundable once sent | Q8 |
| O-6 (model) | Payment model | Pay in full or per season/year installments; auto-renew opt-in | Q5 |
| O-7, O-8 | Refund / cancel policy | Admin-only refunds; all changes are staff-reviewed requests | Q7, Q6 |
| O-9, O-11, O-12, O-16 | Roles, payment/tax approach, LLM, stack | Three staff roles; hosted checkout + tax service; Azure OpenAI; C#/.NET + React + SQL Server | Q9, Q4, Q10, Q14, Q13 |

## Remaining open decisions
| ID | Decision needed | Owner | Placeholder used | Needed by |
|---|---|---|---|---|
| O-1 | Tier inclusions (item quantity/quality per tier) | Product / Finance | 3 tiers, SAMPLE quantities | Before seeds / launch |
| O-2 | Locations, service areas (postal codes), capacity | Operations | 2 sample locations, capacity 10 units/day/area | Launch |
| O-3 | Discount values, eligibility, expiry, **cap percentage** | Marketing / Finance | Cap 30% (ASSUMPTION-014) | Launch |
| O-4 | **Points rates per tier**, redemption value, expiry | Marketing | 1.0/1.5/2.0 per $1; 100 pts = $5 | Launch |
| O-5 | Gift expiry, transferability, pre-send edit rules | Legal / Product | 12 months; non-transferable | Launch |
| O-6 | Installment cadence, renewal notice period, Legal wording | Finance / Legal | Both cadences; notice 30 days | Before US-034 |
| O-10 | Staff MFA requirement | Security | Required | Before US-003 |
| O-11 | Payment provider and tax vendor; saved-method support | Finance / Eng | Provider-agnostic adapters; fakes in tests | Before US-021/US-022 |
| O-12 | Azure OpenAI tenant/region, data terms, hand-off SLA | Eng / Legal | SLA 1 business day | Before US-025 |
| O-13 | Email provider and sender domain | Eng | Adapter | Before US-002 |
| O-14 | Image hosting/CDN; who supplies package photography and alt text | Marketing | Object storage + CDN, placeholder images | Before launch |
| O-15 | Retention vs deletion (orders/tax records, CCPA) | Legal | Retain orders 7 years; anonymize profile on request | Launch |
| O-16 | Hosting and environments | Eng | Container-deployable | Before Launch stage |
| **O-17** | Which "admin" roles may refund: Location Admin (own location) + Central Admin, or Central Admin only | Finance / Ops | Both (ASSUMPTION-006) | **Confirm at gate** |
| **O-18** | Numeric targets for revenue and bookings | Business owner | None; reports only | Before launch |
| O-19 | Single merchant of record vs per-location settlement | Finance | Single merchant | Before US-022 |
| O-20 | Whether prices differ by location | Product / Finance | Global package prices | Before US-009 |
| O-21 | Failed-installment dunning policy | Finance | PAST_DUE + staff queue | Before US-034 |
| **O-22** | **Real package catalog: package names, items, quantities per tier, part prices, default N, extra-room price per tier** | Business owner / Product | SAMPLE: Fall Cozy Home Interior $390/$560/$780, extra room $95/$130/$180, Exterior $290/$430/$620; Spring, Christmas, Summer samples | Before launch (blocks seeds) |
| **O-23** | **Room and area rules: may the room count drop below N (credit)? maximum rooms; are exterior areas optional/individually priced; can one room type repeat; is the extra-room price per tier** | Product / Operations | No reduction below N; max 8; areas included in Exterior price except flagged optional; repeats allowed; extra-room price per tier | **Confirm at gate** |
| O-24 | Whether a customer may mix packages per season/home (e.g. interior from Fall Cozy Home, exterior from another package) | Product | No: one package per plan line (ASSUMPTION-028) | Before US-012 |

## Design assumptions (reversible)
See assumptions.md ASSUMPTION-001..028.
