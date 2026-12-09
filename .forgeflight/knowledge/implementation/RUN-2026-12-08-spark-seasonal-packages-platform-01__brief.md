# Story brief US-028: Location staff operations: capacity, bookings, specialty requests, refunds

Run: RUN-2026-12-08-spark-seasonal-packages-platform-01 | child instance: sb-us028 | branch/worktree: forgeflight/RUN-2026-12-08-spark-seasonal-packages-platform-01/US-028
Epic: EP-007 | Use cases: UC-019 | Depends on (integrated): US-022, US-003, US-006

## Acceptance criteria
- AC-090: Given a Location Admin or Location Crew Manager sets capacity per service area and date for their location, When a booking would exceed capacity, Then it is blocked and the customer is offered other dates of that location. (Q3)
- AC-091: Given staff of a location update an order status or handle a specialty request for that location, When they save, Then the customer sees the new status in order tracking.
- AC-092: Given a Location Admin (own location) or Central Admin issues a refund, When it completes, Then the refund is recorded in the audit log and loyalty points are adjusted; refunds of sent gifts are refused (AC-093). (Q7, Q8; role set pending O-17)
- AC-093: Given a gift that has been sent, When any staff member attempts to refund it, Then the API returns 422 `GIFT_NON_REFUNDABLE` and no money moves; the refund UI explains why. (Q8)
- AC-094: Given a Location Crew Manager of a location, When they view bookings and orders, Then customer contact data is masked except what the service visit requires (name, address, phone, and the package item list for the visit). (ASSUMPTION-011)

## Screens (the HTML prototype is the visual and behavioural source of truth)
Prototype: docs/designs/prototype/ (flow index: docs/designs/prototype/index.html; design tokens: docs/designs/prototype/tokens.css; design system: docs/designs/prototype/design-system.html; read-only, never edit it from a story)
- SCR-041 Bookings [Location staff / Central Admin] docs/designs/prototype/bookings.html | states: default, empty | next: SCR-042 | ACs AC-090, AC-091, AC-092, AC-093, AC-094
- SCR-042 Order admin and refunds [Location staff / Central Admin] docs/designs/prototype/orderadmin.html | states: default, error | next: SCR-043, SCR-044 | ACs AC-090, AC-091, AC-092, AC-093, AC-094
- SCR-043 Specialty quote queue [Location staff / Central Admin] docs/designs/prototype/specialtyq.html | states: default, empty, loading | next: - | ACs AC-090, AC-091, AC-092, AC-093, AC-094
- SCR-048 Capacity and service areas [Location staff / Central Admin] docs/designs/prototype/capacity.html | states: default, full, loading | next: SCR-049 | ACs AC-090, AC-091, AC-092, AC-093, AC-094
Implement each screen from its HTML: same structure/semantics, tokens, copy, responsive behaviour and every listed state (default, empty, loading, error...). Fidelity to the prototype is reviewed by Lens (screens fidelity). If the design must change, stop and report it; do not diverge silently.

## Boundaries
- Files you own: src/api/Spark.Domain/Operations/Booking.cs, src/api/Spark.Application/Operations/BookingService.cs, src/api/Spark.Infrastructure/Operations/BookingConfiguration.cs, src/api/Spark.Infrastructure/Operations/BookingRepository.cs, src/api/Spark.Api/Operations/BookingEndpoints.cs, tests/api/Spark.Application.Tests/Operations/BookingServiceTests.cs, tests/api/Spark.Api.Tests/Operations/BookingApiTests.cs, src/web/src/admin/Bookings.tsx, src/web/src/admin/Bookings.test.tsx, src/web/src/admin/OrderAdmin.tsx, src/web/src/admin/OrderAdmin.test.tsx, src/web/src/admin/SpecialtyQueue.tsx, src/web/src/admin/SpecialtyQueue.test.tsx, src/web/src/admin/Capacity.tsx, src/web/src/admin/Capacity.test.tsx
- Contracts: docs/blueprint/contracts/admin.md, docs/blueprint/contracts/orders.md
- Page designs: -
- Do not edit files owned by other stories; if a change is required, stop and report it (it needs an agreed contract change).

## Protocol (internal bounded loop)
1. `story step --run RUN-2026-12-08-spark-seasonal-packages-platform-01 --story US-028 --step code|test|build|review --result passed|failed --evidence "<cmd + exit code>"` in order; link impl: `link --ac <AC> --impl <path>`; record each AC: `test --ac <AC> ...`.
2. Any failure restarts the loop from code; max 3 failed cycles, then the story and run block for a human.
3. When all four steps passed, the orchestrator runs the accumulated regression suite and `story integrate`.

Context to load: this brief, `kb context --query "Location staff operations: capacity, bookings, specialty requests, refunds" --limit 5`, the files above. Tier: standard (see model-policy.json storyPipeline).
