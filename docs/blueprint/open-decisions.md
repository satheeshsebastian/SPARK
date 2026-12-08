# Open business decisions and assumptions

These are launch-blocking business inputs, not design-gate blockers. All are implemented as **configuration with placeholder seed values**; nothing is hard-coded.

| ID | Decision needed | Owner (proposed) | Placeholder assumption used in design/seed data | Needed by |
|---|---|---|---|---|
| O-1 | Tier inclusions (Essential/Signature/Premium) and price book (per room, per exterior area, add-ons) | Product / Finance | 3 tiers; per-room and per-area pricing; seed values clearly marked SAMPLE | Before Forge seeds / before launch |
| O-2 | Service areas (postal codes) and booking capacity per area/date | Operations | 1 pilot metro, capacity 10 units/day | Launch |
| O-3 | Discount values, eligibility, expiry, stacking, max combined discount | Marketing / Finance | Percent discounts; stack across different types, cap 30% | Launch |
| O-4 | Points earn rate and redemption value, expiry, eligible orders | Marketing | 1 point per $1 on completed eligible orders; 100 points = $5; no expiry | Launch |
| O-5 | Gift terms: expiry, transferability, refund of unredeemed gifts | Legal / Product | 12-month expiry, non-transferable beyond recipient, refund by policy before redemption | Launch |
| O-6 | Multi-year payment schedule (annual vs per season) and renewal policy | Finance / Legal | Pay per season-year on its due date; renewals opt-in only | Before checkout dev (ADR-012) |
| O-7 | Refund policy and who can refund | Finance | Admin only; refund proportional to unperformed services | Launch |
| O-8 | Cancellation and change policy (cut-off, fees) | Operations / Legal | Free change/cancel >= 14 days before service; fee after | Launch |
| O-9 | Staff role permissions matrix | Security / Ops | admin/operations/support per identity contract | Before US-003 |
| O-10 | Staff MFA requirement | Security | MFA required for staff | Before US-003 |
| O-11 | Payment provider and tax approach (provider tax service vs rate table) | Finance / Eng | Hosted-checkout provider with test mode; rate table by region | Before US-018 |
| O-12 | LLM provider, data-processing terms, assistant availability hours and staff response SLA | Eng / Legal | Provider-agnostic adapter; SLA 1 business day | Before US-021 |
| O-13 | Email provider and sender domain | Eng | Provider-agnostic adapter | Before US-002 |
| O-14 | Image hosting/CDN and who supplies design photography with alt text | Marketing | Object storage + CDN; placeholder images | Before launch |
| O-15 | Data retention and legal basis for deletion vs order/tax records; jurisdictions (GDPR/CCPA) | Legal | Retain orders 7 years; delete/anonymize profile on request | Launch |
| O-16 | Hosting/cloud and environments | Eng | Not decided; container deployable | Before Launch stage |

## Design assumptions (reversible, see also intake A-1..A-6)
- AS-1 Authenticated customers only for the assistant and cart; anonymous users can browse catalog.
- AS-2 Recipient does not need an account to redeem a gift.
- AS-3 Taxes and fees are computed by the pricing engine from config; amounts shown at checkout.
- AS-4 Orders are not edited after confirmation except via approved change requests handled by staff.
- AS-5 English, USD, one time zone per service area.
