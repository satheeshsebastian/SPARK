# Story brief US-006: Locations, service areas and location-scoped access

Run: RUN-2026-12-08-spark-seasonal-packages-platform-01 | child instance: sb-us006 | branch/worktree: main
Epic: EP-009 | Use cases: UC-025 | Depends on (integrated): US-003

## Acceptance criteria
- AC-011: Given a Central Admin, When they create a location with name, time zone, service-area postal codes and default capacity, Then it is saved and its postal codes are used for availability; a postal code already owned by another active location is rejected with 422 `AREA_OVERLAP`. (Q3, ASSUMPTION-005)
- AC-012: Given staff assigned to Location A, When they request bookings, capacity, orders, queues or reports of Location B (by id or list), Then the API returns 403/404 with no Location B data, while a Central Admin sees all locations. (Q3, Q9)
- AC-013: Given a Central Admin deactivates a location, When customers check availability, Then its service areas stop being serviceable for new bookings and its existing confirmed orders are unchanged.

## Screens (the HTML prototype is the visual and behavioural source of truth)
Prototype: docs/designs/prototype/ (flow index: docs/designs/prototype/index.html; design tokens: docs/designs/prototype/tokens.css; design system: docs/designs/prototype/design-system.html; read-only, never edit it from a story)
- SCR-047 Locations [Central Admin] docs/designs/prototype/locations.html | states: default, overlap, deactivated, empty, loading | next: SCR-048 | ACs AC-011, AC-012, AC-013
Implement each screen from its HTML: same structure/semantics, tokens, copy, responsive behaviour and every listed state (default, empty, loading, error...). Fidelity to the prototype is reviewed by Lens (screens fidelity). If the design must change, stop and report it; do not diverge silently.

## Boundaries
- Files you own: src/api/Spark.Domain/Locations/Location.cs, src/api/Spark.Application/Locations/LocationService.cs, src/api/Spark.Infrastructure/Locations/LocationConfiguration.cs, src/api/Spark.Infrastructure/Locations/LocationRepository.cs, src/api/Spark.Api/Locations/LocationEndpoints.cs, tests/api/Spark.Application.Tests/Locations/LocationServiceTests.cs, tests/api/Spark.Api.Tests/Locations/LocationApiTests.cs, src/web/src/admin/Locations.tsx, src/web/src/admin/Locations.test.tsx
- Contracts: docs/blueprint/contracts/admin.md
- Page designs: -
- Do not edit files owned by other stories; if a change is required, stop and report it (it needs an agreed contract change).

## Protocol (internal bounded loop)
1. `story step --run RUN-2026-12-08-spark-seasonal-packages-platform-01 --story US-006 --step code|test|build|review --result passed|failed --evidence "<cmd + exit code>"` in order; link impl: `link --ac <AC> --impl <path>`; record each AC: `test --ac <AC> ...`.
2. Any failure restarts the loop from code; max 3 failed cycles, then the story and run block for a human.
3. When all four steps passed, the orchestrator runs the accumulated regression suite and `story integrate`.

Context to load: this brief, `kb context --query "Locations, service areas and location-scoped access" --limit 5`, the files above. Tier: standard (see model-policy.json storyPipeline).
