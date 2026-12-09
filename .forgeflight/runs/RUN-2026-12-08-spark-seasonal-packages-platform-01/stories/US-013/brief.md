# Story brief US-013: Package configuration: interior/exterior/both, room count and types, exterior areas

Run: RUN-2026-12-08-spark-seasonal-packages-platform-01 | child instance: sb-us013 | branch/worktree: main
Epic: EP-002 | Use cases: UC-029 | Depends on (integrated): US-012

## Acceptance criteria
- AC-035: Given a package on a plan line, When the customer chooses interior only, exterior only or both, Then each part is configured independently, an unselected part adds no items or price, and at least one part must be selected. (Q19)
- AC-036: Given the Interior part is selected, When the configurator opens, Then the default room count N of the package is preselected, the customer chooses a room type for each room from the allowed types, and the base interior price already includes those N rooms. (Q20)
- AC-037: Given the customer increases the room count above N, When each additional room is added, Then the price increases by the extra-room price of the chosen tier for each additional room, the room count cannot exceed the maximum rooms, and the breakdown shows N included rooms plus the extra rooms. (Q20)
- AC-038: Given the default room count N, When the customer tries to lower the room count below N, Then the configurator keeps N, explains that N rooms are included in the price and the price does not decrease. (Q20, O-23)
- AC-039: Given the Exterior part is selected, When the configurator shows the areas (entryway, porch, yard), Then the included areas are listed with their items, optional areas can be added at their own price, and the chosen areas are stored on the plan line. (Q19)

## Screens (the HTML prototype is the visual and behavioural source of truth)
Prototype: docs/designs/prototype/ (flow index: docs/designs/prototype/index.html; design tokens: docs/designs/prototype/tokens.css; design system: docs/designs/prototype/design-system.html; read-only, never edit it from a story)
- SCR-013 Configure package: interior, exterior or both [Customer] docs/designs/prototype/configure.html | states: default, validation, loading | next: SCR-014, SCR-017 | ACs AC-035, AC-036, AC-037, AC-038, AC-039
- SCR-014 Rooms: count, types and extra-room price [Customer] docs/designs/prototype/rooms.html | states: default, error | next: SCR-015 | ACs AC-035, AC-036, AC-037, AC-038, AC-039
Implement each screen from its HTML: same structure/semantics, tokens, copy, responsive behaviour and every listed state (default, empty, loading, error...). Fidelity to the prototype is reviewed by Lens (screens fidelity). If the design must change, stop and report it; do not diverge silently.

## Boundaries
- Files you own: src/api/Spark.Domain/Plans/PackageSelection.cs, src/api/Spark.Application/Plans/PackageSelectionService.cs, src/api/Spark.Infrastructure/Plans/PackageSelectionConfiguration.cs, src/api/Spark.Infrastructure/Plans/PackageSelectionRepository.cs, src/api/Spark.Api/Plans/PackageSelectionEndpoints.cs, tests/api/Spark.Application.Tests/Plans/PackageSelectionServiceTests.cs, tests/api/Spark.Api.Tests/Plans/PackageSelectionApiTests.cs, src/web/src/components/PartToggle.tsx, src/web/src/components/PartToggle.test.tsx, src/web/src/pages/PlanConfigure.tsx, src/web/src/pages/PlanConfigure.test.tsx, src/web/src/pages/PlanRooms.tsx, src/web/src/pages/PlanRooms.test.tsx, src/api/Spark.Domain/Plans/RoomRules.cs
- Contracts: docs/blueprint/contracts/packages.md, docs/blueprint/contracts/pricing.md
- Page designs: -
- Do not edit files owned by other stories; if a change is required, stop and report it (it needs an agreed contract change).

## Protocol (internal bounded loop)
1. `story step --run RUN-2026-12-08-spark-seasonal-packages-platform-01 --story US-013 --step code|test|build|review --result passed|failed --evidence "<cmd + exit code>"` in order; link impl: `link --ac <AC> --impl <path>`; record each AC: `test --ac <AC> ...`.
2. Any failure restarts the loop from code; max 3 failed cycles, then the story and run block for a human.
3. When all four steps passed, the orchestrator runs the accumulated regression suite and `story integrate`.

Context to load: this brief, `kb context --query "Package configuration: interior/exterior/both, room count and types, exterior areas" --limit 5`, the files above. Tier: standard (see model-policy.json storyPipeline).
