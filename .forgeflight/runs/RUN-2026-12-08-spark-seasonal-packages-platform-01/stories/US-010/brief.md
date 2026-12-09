# Story brief US-010: Seasons and booking windows

Run: RUN-2026-12-08-spark-seasonal-packages-platform-01 | child instance: sb-us010 | branch/worktree: main
Epic: EP-007 | Use cases: UC-017 | Depends on (integrated): US-003

## Acceptance criteria
- AC-027: Given an authorized Central Admin, When they set season dates and booking windows, Then storefront season availability reflects the windows.

## Screens (the HTML prototype is the visual and behavioural source of truth)
Prototype: docs/designs/prototype/ (flow index: docs/designs/prototype/index.html; design tokens: docs/designs/prototype/tokens.css; design system: docs/designs/prototype/design-system.html; read-only, never edit it from a story)
- SCR-050 Seasons and booking windows [Central Admin] docs/designs/prototype/seasons.html | states: default, error | next: - | ACs AC-027
Implement each screen from its HTML: same structure/semantics, tokens, copy, responsive behaviour and every listed state (default, empty, loading, error...). Fidelity to the prototype is reviewed by Lens (screens fidelity). If the design must change, stop and report it; do not diverge silently.

## Boundaries
- Files you own: src/api/Spark.Domain/AdminCatalog/Season.cs, src/api/Spark.Application/AdminCatalog/SeasonService.cs, src/api/Spark.Infrastructure/AdminCatalog/SeasonConfiguration.cs, src/api/Spark.Infrastructure/AdminCatalog/SeasonRepository.cs, src/api/Spark.Api/AdminCatalog/SeasonEndpoints.cs, tests/api/Spark.Application.Tests/AdminCatalog/SeasonServiceTests.cs, tests/api/Spark.Api.Tests/AdminCatalog/SeasonApiTests.cs, src/web/src/admin/Seasons.tsx, src/web/src/admin/Seasons.test.tsx
- Contracts: docs/blueprint/contracts/admin.md
- Page designs: -
- Do not edit files owned by other stories; if a change is required, stop and report it (it needs an agreed contract change).

## Protocol (internal bounded loop)
1. `story step --run RUN-2026-12-08-spark-seasonal-packages-platform-01 --story US-010 --step code|test|build|review --result passed|failed --evidence "<cmd + exit code>"` in order; link impl: `link --ac <AC> --impl <path>`; record each AC: `test --ac <AC> ...`.
2. Any failure restarts the loop from code; max 3 failed cycles, then the story and run block for a human.
3. When all four steps passed, the orchestrator runs the accumulated regression suite and `story integrate`.

Context to load: this brief, `kb context --query "Seasons and booking windows" --limit 5`, the files above. Tier: standard (see model-policy.json storyPipeline).
