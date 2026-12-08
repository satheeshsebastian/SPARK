# Assumptions — BRD-SPARK-PACKAGES-v2.0

Format: statement, risk, validation required, impact if it fails, referenced stories. ASSUMPTION-001..021 carry over from rev. 2 (BMAD-Q1..Q17); ASSUMPTION-022..028 are new for the package model (BMAD-Q18..Q21).

| ID | Statement | Risk | Validate? | If it fails | Stories |
|---|---|---|---|---|---|
| ASSUMPTION-001 | Anonymous users may browse packages and availability; cart, checkout and assistant need a signed-in customer. | LOW | No | Add guest checkout later (additive) | US-002, US-019, US-025 |
| ASSUMPTION-002 | A gift recipient needs no account to redeem. | LOW | Yes | Add recipient account step | US-023 |
| ASSUMPTION-003 | Confirmed orders change only through a staff-approved change request (BMAD-Q6). | LOW | No | n/a (decided) | US-024, US-033 |
| ASSUMPTION-004 | Each location has one IANA time zone; capacity and send dates use it. | MEDIUM | Yes | Date-boundary bugs; per-area zone | US-006, US-028 |
| ASSUMPTION-005 | A service address belongs to exactly one location; service-area postal codes of different locations do not overlap; overlaps are rejected on save. | MEDIUM | Yes | Needs a routing rule | US-006, US-018 |
| ASSUMPTION-006 | "Admin-only refunds" (BMAD-Q7) = Location Admin (own location) and Central Admin (all); Crew Manager never refunds; configurable matrix. | MEDIUM | **Yes (gate: O-17)** | Restrict to Central Admin by config | US-003, US-028 |
| ASSUMPTION-007 | If the tax service is down, checkout is blocked with a retry message; no estimated tax; no order created. | MEDIUM | Yes | Fallback rate table | US-021 |
| ASSUMPTION-008 | The hosted provider supports a saved payment method/mandate for installments and renewals. | HIGH | **Yes (before US-034)** | Customer-return payments per due date | US-034 |
| ASSUMPTION-009 | A failed installment becomes PAST_DUE, notifies the customer, creates a staff queue item, never auto-cancels services. | MEDIUM | Yes | Dunning policy | US-034 |
| ASSUMPTION-010 | Renewal uses terms published at purchase; customer emailed >= 30 days before renewal; may revoke any time before the charge. | HIGH | Yes (Legal, O-6) | State-law violations | US-034 |
| ASSUMPTION-011 | Permission matrix: Crew Manager = bookings/capacity/status of own location; Location Admin adds staff, specialty quotes, change review, service-area edits in assigned area, refunds; Central Admin = everything incl. items, packages, tiers, add-ons, seasons, pricing. | MEDIUM | Yes | Data-only matrix change | US-003, US-006, US-027 |
| ASSUMPTION-012 | Item, package, tier, add-on, price, discount, loyalty and gift config is global (Central Admin), not per location. | MEDIUM | Yes | Location price books need a contract change | US-007..US-010, US-027 |
| ASSUMPTION-013 | Placeholder points 1.0 / 1.5 / 2.0 per $1 for Essential / Signature / Premium; 100 points = $5; no expiry; configurable (BMAD-Q11). | LOW | Yes (O-4) | Config edit | US-017 |
| ASSUMPTION-014 | Placeholder discount cap 30% of eligible subtotal; ascending priority until the cap (BMAD-Q12). | LOW | Yes (O-3) | Config edit | US-016 |
| ASSUMPTION-015 | Gift: 12-month redemption expiry; non-transferable; non-refundable once sent (BMAD-Q8). | MEDIUM | Yes (O-5) | Terms edit | US-020, US-023 |
| ASSUMPTION-016 | Staff MFA is required. | LOW | Yes (O-10) | Policy edit | US-003 |
| ASSUMPTION-017 | Azure OpenAI in a tenant/region acceptable to Legal; prompts carry first name, cart/package selection and public catalog data only; no training on customer data. | MEDIUM | Yes (O-12) | Region/terms change | US-025, US-026 |
| ASSUMPTION-018 | "Revenue and bookings only" limits launch success reporting; no marketing analytics. | LOW | No | Additive later | US-029 |
| ASSUMPTION-019 | One merchant of record; no per-location settlement. | MEDIUM | Yes | Connect/marketplace model | US-022, US-029 |
| ASSUMPTION-020 | BRD performance targets are acceptable. | LOW | Yes | Retune | US-001 |
| ASSUMPTION-021 | Hosting on Azure, .NET LTS, SQL Server 2022-compatible schema; final hosting open (O-16). | MEDIUM | Yes | Container-portable design | US-001 |
| ASSUMPTION-022 | **Package contents, item quantities and prices in all docs and the prototype are SAMPLE placeholders** (e.g. Fall Cozy Home Interior $390/$560/$780, extra room $95/$130/$180, Exterior $290/$430/$620). The business supplies the real catalog before launch. | HIGH | **Yes (O-22)** | Data entry only; no code change | US-007..US-009 |
| ASSUMPTION-023 | Every package has exactly two parts, Interior and Exterior; an order line selects interior only, exterior only or both; at least one part is required. | LOW | No | n/a (BMAD-Q19) | US-009, US-013 |
| ASSUMPTION-024 | The room count of the Interior part cannot go below the package default N (no discount for fewer rooms) and has a configurable maximum (sample 8). | MEDIUM | **Yes (O-23)** | Add a reduction rule or minimum-price rule (data) | US-013 |
| ASSUMPTION-025 | Prices are stored explicitly per part and per tier (Interior base incl. N rooms, extra-room price, Exterior), not derived by a tier multiplier. | MEDIUM | Yes | Switch to multiplier rules (pricing engine only) | US-009, US-014 |
| ASSUMPTION-026 | Exterior areas (entryway, porch, yard, ...) are included in the Exterior part price by default; an area may be flagged optional with its own price. | MEDIUM | Yes (O-23) | Per-area pricing becomes mandatory | US-009, US-013 |
| ASSUMPTION-027 | A confirmed order stores an immutable snapshot of the selection (parts, tier, rooms and types, areas, items and quantities, add-ons, prices, discounts, tax); retiring or editing a package never alters it. | LOW | No | n/a (requirement 6) | US-022, US-024 |
| ASSUMPTION-028 | One package per plan line (home, season, year); several lines per cart; room types may repeat (two bedrooms). | LOW | Yes | Allow mixed packages per season (additive) | US-012, US-013 |
