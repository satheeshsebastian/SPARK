# Story brief US-012: Seasonal plan builder: home, seasons, years and package per season

Run: RUN-2026-12-08-spark-seasonal-packages-platform-01 | child instance: sb-us012 | branch/worktree: main
Epic: EP-002 | Use cases: UC-005 | Depends on (integrated): US-003, US-004, US-011

## Acceptance criteria
- AC-032: Given the four collections Fall, Spring, Christmas and Summer, When the plan builder loads, Then only seasons inside an open booking window are selectable and closed seasons show their opening date.
- AC-033: Given a customer selects several seasons across one or more years for a home, When they add them, Then each season and year becomes its own plan line with one package chosen for it.
- AC-034: Given a plan line for one season, When the customer picks a package, Then only published packages of that collection are offered and a package outside its seasonal window is rejected with its restriction reason.

## Screens (the HTML prototype is the visual and behavioural source of truth)
Prototype: docs/designs/prototype/ (flow index: docs/designs/prototype/index.html; design tokens: docs/designs/prototype/tokens.css; design system: docs/designs/prototype/design-system.html; read-only, never edit it from a story)
- SCR-012 Seasonal plan builder [Customer] docs/designs/prototype/planbuilder.html | states: default, empty, error | next: SCR-013, SCR-019 | ACs AC-032, AC-033, AC-034
Implement each screen from its HTML: same structure/semantics, tokens, copy, responsive behaviour and every listed state (default, empty, loading, error...). Fidelity to the prototype is reviewed by Lens (screens fidelity). If the design must change, stop and report it; do not diverge silently.

## Boundaries
- Files you own: src/api/Spark.Domain/Plans/PlanLine.cs, src/api/Spark.Application/Plans/PlanLineService.cs, src/api/Spark.Infrastructure/Plans/PlanLineConfiguration.cs, src/api/Spark.Infrastructure/Plans/PlanLineRepository.cs, src/api/Spark.Api/Plans/PlanLineEndpoints.cs, tests/api/Spark.Application.Tests/Plans/PlanLineServiceTests.cs, tests/api/Spark.Api.Tests/Plans/PlanLineApiTests.cs, src/web/src/pages/PlanBuilder.tsx, src/web/src/pages/PlanBuilder.test.tsx
- Contracts: docs/blueprint/contracts/catalog.md
- Page designs: -
- Do not edit files owned by other stories; if a change is required, stop and report it (it needs an agreed contract change).

## Protocol (internal bounded loop)
1. `story step --run RUN-2026-12-08-spark-seasonal-packages-platform-01 --story US-012 --step code|test|build|review --result passed|failed --evidence "<cmd + exit code>"` in order; link impl: `link --ac <AC> --impl <path>`; record each AC: `test --ac <AC> ...`.
2. Any failure restarts the loop from code; max 3 failed cycles, then the story and run block for a human.
3. When all four steps passed, the orchestrator runs the accumulated regression suite and `story integrate`.

Context to load: this brief, `kb context --query "Seasonal plan builder: home, seasons, years and package per season" --limit 5`, the files above. Tier: standard (see model-policy.json storyPipeline).
