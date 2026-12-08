# User stories (rev. 2)

Machine-readable spec (files, contracts, deps, pages) lives in the run record and is rendered in [story-plan.md](story-plan.md). **Rev. 2 changes the target stack to C#/.NET + React + SQL Server and adds US-029..US-031; the story-plan.md file list and the run record still hold rev. 1 (TypeScript) paths until reconciled (blueprint.md section 11).** ACs: [../blueprint/acceptance-criteria.md](../blueprint/acceptance-criteria.md).

| Story | Epic / UC | As a ... I want ... so that ... | ACs | Depends on |
|---|---|---|---|---|
| US-001 (rev) | EP-008 / UC-024 | developer, a bootstrapped .NET solution + React app with CI and a health check that includes SQL Server connectivity | AC-001 | - |
| US-002 | EP-001 / UC-001 | customer, to register and sign in safely | AC-002..004 | US-001 |
| US-003 (rev) | EP-008 / UC-021 | business, separate customer and staff access with roles Location Crew Manager, Location Admin, Central Admin and a configurable permission matrix | AC-005, 006 | US-002 |
| US-004 (rev) | EP-001 / UC-002 | customer, to manage contact details and several US homes | AC-007..009 | US-002 |
| US-005 | EP-001 / UC-002 | customer, to set decorating preferences | AC-010 | US-004 |
| US-006 (rev) | EP-001 / UC-003 | customer, to know if my address is serviceable and by which location | AC-011, 012 | US-004, **US-029** |
| US-007 | EP-002 / UC-006 | customer, to filter a gallery and view design detail | AC-013..015 | US-001 |
| US-008 | EP-002 / UC-005 | customer, to pick seasons and years and interior/exterior per home | AC-016..018 | US-003, 004, 007 |
| US-009 | EP-002 / UC-005 | customer, to set room types/counts and exterior areas | AC-019, 020 | US-008 |
| US-010 | EP-002 / UC-007 | customer, to request specialty decor and see unconfirmed costs | AC-021, 022 | US-009 |
| US-011 | EP-003 / UC-008 | customer, to compare tiers and see price update live | AC-023, 024 | US-007, 009 |
| US-012 (rev) | EP-003 / UC-008 | customer, to see every applied discount, stacked up to a cap, with savings | AC-025..027, **AC-080** | US-011 |
| US-013 (rev) | EP-003 / UC-009 | customer, to earn tier-based points, view and redeem them | AC-028..031, **AC-081** | US-012 |
| US-014 | EP-001 / UC-004 | customer, a personalized home with offers and points plus full catalog access | AC-032, 033 | US-005, 007, 013 |
| US-015 | EP-004 / UC-010 | customer, one cart for homes, seasons, years and recipients | AC-034..036 | US-010, 011, 012 |
| US-016 (rev) | EP-004 / UC-011 | customer, to gift a package knowing it is non-refundable once sent | AC-037, 038 | US-015 |
| US-017 (rev) | EP-004 / UC-013 | customer, validated checkout with tax-service sales tax, itemized total and clear terms | AC-039..041, **AC-082, 083** | US-015, 006 |
| US-018 (rev) | EP-004 / UC-013 | customer, to pay on the provider's hosted page and get a receipt, with the order created only after payment | AC-042..044, **AC-087** | US-017 |
| US-019 (rev) | EP-004 / UC-012 | gift recipient, to confirm my address and pick a date of the serving location | AC-045, 046 | US-016, 018, 006 |
| US-020 (rev) | EP-005 / UC-014 | customer, to track orders and **submit** change/cancellation requests that staff review | AC-047, 048 | US-018 |
| US-021 (rev) | EP-006 / UC-015 | customer, to chat (Azure OpenAI) and have the assistant recommend, price and edit my cart | AC-049, 050 | US-015, 012 |
| US-022 (rev) | EP-006 / UC-015, 016 | customer, the assistant to never take card details or place orders, and to hand off to staff; model via adapter | AC-051..053, **AC-084** | US-021, 018 |
| US-023 (rev) | EP-007 / UC-017 | Central Admin, to configure seasons, designs, categories, tiers | AC-054..056 | US-003, 007 |
| US-024 (rev) | EP-007 / UC-018 | Central Admin, to set prices, discount cap, tier points rates and rules with audit | AC-057..059 | US-023, 012 |
| US-025 (rev) | EP-007 / UC-019 | location staff, to manage capacity, orders and specialty requests; admins to refund (never sent gifts) | AC-060..062, **AC-079, 086** | US-018, 003, 029 |
| US-026 (rev) | EP-007 / UC-020 | staff, reports focused on revenue and bookings by location | AC-063, **AC-085** | US-018, 013, 012, 029 |
| US-027 | EP-008 / UC-022 | customer, a responsive accessible UI on any device | AC-064..066 | US-001 |
| US-028 | EP-008 / UC-023 | customer, my personal data protected, exportable and deletable | AC-067, 068 | US-004 |
| **US-029 (new)** | EP-009 / UC-025 | Central Admin, to manage locations, their service areas, time zones and capacity defaults, with location-scoped access enforced everywhere | AC-069..071 | US-003 |
| **US-030 (new)** | EP-005, EP-009 / UC-026, UC-027 | Location Admin, to manage my location's crew managers and to approve/deny change and cancellation requests | AC-072..074 | US-020, US-029 |
| **US-031 (new)** | EP-004 / UC-028 | customer, to choose pay-in-full or installments and opt in to auto-renew; business to handle failed installments | AC-075..078 | US-018, US-017 |

## Proposed .NET ownership (replaces rev. 1 `src/api/src/modules/*` paths when the record is reconciled)
Pattern per story: `src/api/Spark.Domain/<Module>/*`, `src/api/Spark.Application/<Module>/*`, `src/api/Spark.Infrastructure/<Module>/*`, `src/api/Spark.Api/<Module>Endpoints.cs`, `src/web/src/pages/*`, `tests/api/Spark.<Layer>.Tests/<Module>/*`. Examples: US-001 `Spark.sln`, `src/api/Spark.Api/Program.cs`, `.github/workflows/ci.yml`; US-003 `Spark.Application/Rbac/*`, `Spark.Api/Auth/*`; US-029 `Spark.Domain/Locations/*`, `Spark.Application/Locations/*`, `src/web/src/admin/Locations.tsx`; US-030 `Spark.Application/ChangeRequests/*`, `src/web/src/admin/ChangeRequestQueue.tsx`; US-031 `Spark.Application/Installments/*`, `Spark.Infrastructure/Jobs/InstallmentChargeJob.cs`, `src/web/src/components/PaymentOptions.tsx`.

## Proposed build order changes
US-029 joins Wave 4 (after US-003; before US-006 and US-025 which now depend on it, so US-006 moves to Wave 5). US-030 joins Wave 12 after US-020 and US-029. US-031 joins Wave 11 after US-018 (then US-019/020/022/025 as before). Total: 31 stories, 87 ACs.

Definition of done per story: failing test first (xUnit/Vitest), ACs linked to implementation and test evidence, regression suite green, `dotnet build -warnaserror`, `dotnet test`, web lint/typecheck/build green, no contract change without Blueprint change.
