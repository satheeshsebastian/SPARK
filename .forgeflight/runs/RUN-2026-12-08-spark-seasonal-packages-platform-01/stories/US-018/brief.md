# Story brief US-018: Service availability by address and serving location

Run: RUN-2026-12-08-spark-seasonal-packages-platform-01 | child instance: sb-us018 | branch/worktree: main
Epic: EP-001 | Use cases: UC-003 | Depends on (integrated): US-004, US-006

## Acceptance criteria
- AC-055: Given a home address whose postal code is in an active service area of a location, When availability is checked, Then the home shows as serviceable, shows its serving location name and its next bookable date from that location's capacity. (Q3)
- AC-056: Given a home address outside every service area, When availability is checked, Then the customer sees a not-serviceable message before checkout and cannot check out package lines for that home.

## Screens (the HTML prototype is the visual and behavioural source of truth)
Prototype: docs/designs/prototype/ (flow index: docs/designs/prototype/index.html; design tokens: docs/designs/prototype/tokens.css; design system: docs/designs/prototype/design-system.html; read-only, never edit it from a story)
- SCR-008 Service availability check [Customer] docs/designs/prototype/availability.html | states: default, unavailable, loading, error | next: SCR-011, SCR-027 | ACs AC-055, AC-056
Implement each screen from its HTML: same structure/semantics, tokens, copy, responsive behaviour and every listed state (default, empty, loading, error...). Fidelity to the prototype is reviewed by Lens (screens fidelity). If the design must change, stop and report it; do not diverge silently.

## Boundaries
- Files you own: src/api/Spark.Domain/Locations/Availability.cs, src/api/Spark.Application/Locations/AvailabilityService.cs, src/api/Spark.Infrastructure/Locations/AvailabilityConfiguration.cs, src/api/Spark.Infrastructure/Locations/AvailabilityRepository.cs, src/api/Spark.Api/Locations/AvailabilityEndpoints.cs, tests/api/Spark.Application.Tests/Locations/AvailabilityServiceTests.cs, tests/api/Spark.Api.Tests/Locations/AvailabilityApiTests.cs, src/web/src/pages/Availability.tsx, src/web/src/pages/Availability.test.tsx
- Contracts: docs/blueprint/contracts/catalog.md
- Page designs: -
- Do not edit files owned by other stories; if a change is required, stop and report it (it needs an agreed contract change).

## Protocol (internal bounded loop)
1. `story step --run RUN-2026-12-08-spark-seasonal-packages-platform-01 --story US-018 --step code|test|build|review --result passed|failed --evidence "<cmd + exit code>"` in order; link impl: `link --ac <AC> --impl <path>`; record each AC: `test --ac <AC> ...`.
2. Any failure restarts the loop from code; max 3 failed cycles, then the story and run block for a human.
3. When all four steps passed, the orchestrator runs the accumulated regression suite and `story integrate`.

Context to load: this brief, `kb context --query "Service availability by address and serving location" --limit 5`, the files above. Tier: standard (see model-policy.json storyPipeline).
