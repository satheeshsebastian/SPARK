# Assumptions — BRD-2026-12-08-spark-seasonal-decorating-platform (v1.1)

Superseded and removed (replaced by BMAD answers): old AS-5 (English/USD/one time zone only -> now BMAD-Q10 plus ASSUMPTION-004), old AS-3 (taxes from pricing-engine config -> tax service, BMAD-Q10), old ADR-001 stack assumption TypeScript/Node/PostgreSQL (BMAD-Q13), old O-7/O-8 placeholder policies (BMAD-Q6/Q7), old O-3/O-4 placeholder models (BMAD-Q11/Q12; only numeric values stay placeholders), old "auto-renew off by default pending policy" (BMAD-Q5).

Format: statement, risk, validation required, impact if it fails, referenced stories.

| ID | Statement | Risk | Validate? | If it fails | Stories |
|---|---|---|---|---|---|
| ASSUMPTION-001 | Anonymous users may browse catalog and availability; cart, checkout and assistant need a signed-in customer. | LOW | No | Add guest checkout later (additive) | US-002, US-015, US-021 |
| ASSUMPTION-002 | A gift recipient needs no account to redeem. | LOW | Yes | Add recipient account step | US-019 |
| ASSUMPTION-003 | Confirmed orders change only through a staff-approved change request (BMAD-Q6). | LOW | No | n/a (decided) | US-020, US-030 |
| ASSUMPTION-004 | Each location has one IANA time zone; capacity dates and send dates use it. | MEDIUM | Yes | Date-boundary bugs; add per-area zone | US-006, US-014 |
| ASSUMPTION-005 | A service address belongs to exactly one location; service areas (postal codes) of different locations do not overlap; overlaps are rejected on save. | MEDIUM | Yes | Need a routing rule (nearest/priority) | US-006, US-014 |
| ASSUMPTION-006 | "Admin-only refunds" (BMAD-Q7) means Location Admin (own location only) and Central Admin (all). Location Crew Manager can never refund. Permission is a configurable matrix. | MEDIUM | **Yes (gate: O-17)** | Restrict to Central Admin by config change | US-003, US-025 |
| ASSUMPTION-007 | If the tax service is unavailable, checkout is blocked with a retry message; no estimated tax is used and no order is created. | MEDIUM | Yes | Business may prefer fallback rate table | US-017 |
| ASSUMPTION-008 | The chosen hosted provider supports saving a payment method / mandate for later installments and renewals. | HIGH | **Yes (before US-018/031)** | Installments need customer-return payments per due date | US-018, US-031 |
| ASSUMPTION-009 | A failed installment moves the order installment to PAST_DUE, notifies the customer, adds a staff queue item, and never auto-cancels services. | MEDIUM | Yes | Dunning policy needed | US-031 |
| ASSUMPTION-010 | Renewal charges use renewal terms published at purchase; the customer is emailed >= 30 days before each renewal (placeholder) and can revoke auto-renew anytime before the charge. | HIGH | Yes (Legal, O-6) | State-law violations | US-031 |
| ASSUMPTION-011 | Location Crew Manager: view/update bookings, capacity, order status for own location. Location Admin: crew manager powers plus location staff accounts, specialty quotes, change-request review, service-area postal-code edits within assigned area, refunds (ASSUMPTION-006). Central Admin: all, plus locations, global config, audit. | MEDIUM | Yes | Matrix changes (data only) | US-003, US-006, US-030 |
| ASSUMPTION-012 | Prices, tiers, discount, loyalty and gift config are global (central admin), not per location. | MEDIUM | Yes | Location price books need contract change | US-024 |
| ASSUMPTION-013 | Placeholder points: 1.0 / 1.5 / 2.0 points per $1 (Essential / Signature / Premium), 100 points = $5, no expiry. All configurable (BMAD-Q11). | LOW | Yes (O-4) | Config edit | US-013 |
| ASSUMPTION-014 | Placeholder discount cap 30% of eligible subtotal; discounts applied in ascending priority until the cap (BMAD-Q12). | LOW | Yes (O-3) | Config edit | US-012 |
| ASSUMPTION-015 | Gift: 12-month redemption expiry; non-transferable beyond the recipient; non-refundable once sent (BMAD-Q8); before send date, changes only via staff-reviewed request. | MEDIUM | Yes (O-5) | Terms edit; Legal | US-016, US-019 |
| ASSUMPTION-016 | Staff MFA is required. | LOW | Yes (O-10) | Policy edit | US-003 |
| ASSUMPTION-017 | Azure OpenAI is used in a tenant/region and data-processing terms acceptable to Legal; prompts carry only first name, cart and public catalog data; no model training on customer data. | MEDIUM | Yes (O-12) | Region/terms change | US-021, US-022 |
| ASSUMPTION-018 | "Revenue and bookings only" limits launch success reporting to those two measures; no marketing-analytics integration. | LOW | No | Additive later | US-026 |
| ASSUMPTION-019 | One merchant of record collects all payments; no per-location settlement or payout split. | MEDIUM | Yes | Provider connect/marketplace model | US-018, US-026 |
| ASSUMPTION-020 | Performance targets in the BRD (quote p95 < 500 ms etc.; 500 concurrent sessions) are acceptable. | LOW | Yes | Retune | US-001 |
| ASSUMPTION-021 | Hosting is Azure (App Service / Container Apps, Azure SQL or SQL Server, Key Vault), .NET current LTS, SQL Server 2022-compatible schema. Final hosting stays open (O-16). | MEDIUM | Yes | Container-portable design limits impact | US-001 |
