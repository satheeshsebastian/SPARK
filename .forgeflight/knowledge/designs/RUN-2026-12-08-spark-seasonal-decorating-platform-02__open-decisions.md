# Open business decisions and assumptions (rev. after BMAD dialogue)

Source of truth for assumptions: [../requirements/assumptions.md](../requirements/assumptions.md). Dialogue: [../requirements/bmad-dialogue.md](../requirements/bmad-dialogue.md).
All remaining items are launch-blocking business inputs, implemented as **configuration with placeholder seed values**; none is hard-coded.

## Closed by the human (BMAD dialogue)
| ID | Was | Decision | BMAD |
|---|---|---|---|
| O-3 (model) | Discount stacking model | All eligible discounts stack up to a configurable cap (values remain open as O-3) | Q12 |
| O-4 (model) | Points model | Tier-based earning (values remain open as O-4) | Q11 |
| O-5 (part) | Gift refund | Non-refundable once sent (expiry value remains open) | Q8 |
| O-6 (model) | Multi-year payment/renewal model | Customer chooses pay-in-full or per season/year installments; auto-renew opt-in | Q5 |
| O-7 | Refund policy and who refunds | Admin-only refunds (which admin roles: see O-17) | Q7 |
| O-8 | Cancellation/change policy | All cancellations/changes are requests reviewed by staff | Q6 |
| O-9 (roles) | Staff role matrix | Roles: Location Crew Manager, Location Admin, Central Admin; single customer account type (matrix details: ASSUMPTION-011) | Q9 |
| O-11 (approach) | Payment and tax approach | Hosted provider checkout (Stripe Checkout / PayPal / Adyen); sales tax via a tax service (vendors remain open) | Q4, Q10 |
| O-12 (provider) | LLM provider | Azure OpenAI | Q14 |
| O-16 (stack) | Stack | C#/.NET API + React + SQL Server (hosting remains open) | Q13 |
| New | Customers; business model; locations; geography; metrics | Residential B2C; single multi-state business with per-location crews; US/USD/English; revenue and bookings only | Q1, Q2, Q3, Q10, Q15 |

## Remaining open decisions
| ID | Decision needed | Owner | Placeholder used | Needed by |
|---|---|---|---|---|
| O-1 | Tier inclusions and price book (per room, per exterior area, add-ons) | Product / Finance | 3 tiers, SAMPLE prices | Before Forge seeds / launch |
| O-2 | Locations, their service areas (postal codes) and booking capacity | Operations | 2 sample locations, capacity 10 units/day/area | Launch |
| O-3 | Discount values, eligibility, expiry, **cap percentage** | Marketing / Finance | Cap 30% (ASSUMPTION-014) | Launch |
| O-4 | **Points rates per tier**, redemption value, expiry, eligible orders | Marketing | 1.0/1.5/2.0 per $1; 100 pts = $5 (ASSUMPTION-013) | Launch |
| O-5 | Gift expiry, transferability, pre-send edit rules | Legal / Product | 12 months; non-transferable (ASSUMPTION-015) | Launch |
| O-6 | Installment cadence details (per season vs per year default), renewal notice period, Legal wording | Finance / Legal | Both offered; notice 30 days (ASSUMPTION-010) | Before US-031 |
| O-10 | Staff MFA requirement | Security | Required (ASSUMPTION-016) | Before US-003 |
| O-11 | Which payment provider (Stripe / PayPal / Adyen), which tax service vendor; provider must support saved methods (ASSUMPTION-008) | Finance / Eng | Provider-agnostic adapters; fakes in tests | Before US-017/US-018 |
| O-12 | Azure OpenAI tenant/region, data terms, staff handoff SLA | Eng / Legal | SLA 1 business day (ASSUMPTION-017) | Before US-021 |
| O-13 | Email provider and sender domain | Eng | Adapter | Before US-002 |
| O-14 | Image hosting/CDN, who supplies design photography and alt text | Marketing | Object storage + CDN, placeholder images | Before launch |
| O-15 | Retention vs deletion (orders/tax records, CCPA for CA) | Legal | Retain orders 7 years; anonymize profile on request | Launch |
| O-16 | Hosting and environments (Azure assumed, ASSUMPTION-021) | Eng | Container-deployable | Before Launch stage |
| **O-17** | **Which "admin" roles may refund: Location Admin (own location) + Central Admin, or Central Admin only?** | Finance / Ops | Both (ASSUMPTION-006); permission matrix is configuration | **Confirm at gate** |
| **O-18** | Numeric targets for revenue and bookings | Business owner | None; reports only | Before launch |
| **O-19** | Franchise financial model: single merchant of record vs per-location settlement (ASSUMPTION-019) | Finance | Single merchant | Before US-018 |
| **O-20** | Whether prices may differ by location (ASSUMPTION-012) | Product / Finance | Global price book | Before US-024 |
| **O-21** | Failed-installment dunning policy (retries, grace period; ASSUMPTION-009) | Finance | PAST_DUE + staff queue, no auto-cancel | Before US-031 |

## Design assumptions (reversible)
See assumptions.md ASSUMPTION-001..021 (replaces old AS-1..AS-5).
