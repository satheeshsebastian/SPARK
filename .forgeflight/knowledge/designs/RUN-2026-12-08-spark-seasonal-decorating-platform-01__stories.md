# User stories

Machine-readable spec (files, contracts, deps, pages) lives in the run record and is rendered in [story-plan.md](story-plan.md) (build waves). ACs are in [../blueprint/acceptance-criteria.md](../blueprint/acceptance-criteria.md). Each story is built later by its own child instance (own context/branch).

| Story | Epic / UC | As a ... I want ... so that ... | ACs | Depends on |
|---|---|---|---|---|
| US-001 | EP-008 / UC-024 | developer, a bootstrapped monorepo with CI and health check, so every story builds on a verified base | AC-001 | - |
| US-002 | EP-001 / UC-001 | customer, to register and sign in safely, so I can manage my account | AC-002..004 | US-001 |
| US-003 | EP-008 / UC-021 | business, separate customer and staff access with roles, so sensitive actions are restricted | AC-005, 006 | US-002 |
| US-004 | EP-001 / UC-002 | customer, to manage contact details and several homes, so I can decorate each | AC-007..009 | US-002 |
| US-005 | EP-001 / UC-002 | customer, to set decorating preferences, so recommendations fit me | AC-010 | US-004 |
| US-006 | EP-001 / UC-003 | customer, to know if my address is serviceable, so I don't waste time before checkout | AC-011, 012 | US-004 |
| US-007 | EP-002 / UC-006 | customer, to filter a gallery and view design detail, so I can choose designs | AC-013..015 | US-001 |
| US-008 | EP-002 / UC-005 | customer, to pick seasons and years and interior/exterior per home, so I build the plan I want | AC-016..018 | US-003, 004, 007 |
| US-009 | EP-002 / UC-005 | customer, to set room types/counts and exterior areas, so the scope and price are accurate | AC-019, 020 | US-008 |
| US-010 | EP-002 / UC-007 | customer, to request specialty decor and see unconfirmed costs, so I'm not surprised later | AC-021, 022 | US-009 |
| US-011 | EP-003 / UC-008 | customer, to compare tiers and see price update live, so I choose confidently | AC-023, 024 | US-007, 009 |
| US-012 | EP-003 / UC-008 | customer, to see every applied discount and savings, so I trust the price | AC-025..027 | US-011 |
| US-013 | EP-003 / UC-009 | customer, to earn, view and redeem points, so I'm rewarded for loyalty | AC-028..031 | US-012 |
| US-014 | EP-001 / UC-004 | customer, a personalized home with offers and points plus full catalog access | AC-032, 033 | US-005, 007, 013 |
| US-015 | EP-004 / UC-010 | customer, one cart for homes, seasons, years and recipients, so I check out once | AC-034..036 | US-010, 011, 012 |
| US-016 | EP-004 / UC-011 | customer, to gift a package with a message, so loved ones get a decorated home | AC-037, 038 | US-015 |
| US-017 | EP-004 / UC-013 | customer, validated checkout with an itemized total and clear multi-year terms | AC-039..041 | US-015, 006 |
| US-018 | EP-004 / UC-013 | customer, to pay securely and get a receipt, with the order created only after payment | AC-042..044 | US-017 |
| US-019 | EP-004 / UC-012 | gift recipient, to confirm my address and pick a date, so the service is scheduled | AC-045, 046 | US-016, 018, 006 |
| US-020 | EP-005 / UC-014 | customer, to track orders and request changes/cancellations | AC-047, 048 | US-018 |
| US-021 | EP-006 / UC-015 | customer, to chat about what I want and have the assistant recommend, price and edit my cart | AC-049, 050 | US-015, 012 |
| US-022 | EP-006 / UC-015, 016 | customer, the assistant to never take card details or place orders, and to hand off to staff | AC-051..053 | US-021, 018 |
| US-023 | EP-007 / UC-017 | staff, to configure seasons, designs, categories, tiers and areas | AC-054..056 | US-003, 007 |
| US-024 | EP-007 / UC-018 | admin, to set prices and rules with audit, without changing confirmed orders | AC-057..059 | US-023, 012 |
| US-025 | EP-007 / UC-019 | staff, to manage capacity, orders, specialty requests and refunds | AC-060..062 | US-018, 003 |
| US-026 | EP-007 / UC-020 | staff, basic business reports | AC-063 | US-018, 013, 012 |
| US-027 | EP-008 / UC-022 | customer, a responsive accessible UI on any device | AC-064..066 | US-001 |
| US-028 | EP-008 / UC-023 | customer, my personal data protected, exportable and deletable | AC-067, 068 | US-004 |

Page designs: [../designs](../designs). Definition of done per story: failing test first, ACs linked to implementation and test evidence, regression suite green, lint/typecheck/build green, no contract change without Blueprint change.
