# Story brief US-032: Personalized home and full package browse

Run: RUN-2026-12-08-spark-seasonal-packages-platform-01 | child instance: sb-us032 | branch/worktree: forgeflight/RUN-2026-12-08-spark-seasonal-packages-platform-01/US-032
Epic: EP-001 | Use cases: UC-004 | Depends on (integrated): US-005, US-011, US-017

## Acceptance criteria
- AC-104: Given a signed-in customer with stated interests, When the home page loads, Then it shows packages matching those interests, eligible loyalty offers and the current points balance.
- AC-105: Given any signed-in customer, When they choose browse full catalog, Then all published packages are available regardless of stated preferences.

## Screens (the HTML prototype is the visual and behavioural source of truth)
Prototype: docs/designs/prototype/ (flow index: docs/designs/prototype/index.html; design tokens: docs/designs/prototype/tokens.css; design system: docs/designs/prototype/design-system.html; read-only, never edit it from a story)
- SCR-001 Storefront: seasonal packages [Customer] docs/designs/prototype/storefront.html | states: default, empty, error | next: SCR-002, SCR-036, SCR-009, SCR-010, SCR-003 | ACs AC-104, AC-105
- SCR-004 Home (personalized) [Customer] docs/designs/prototype/home.html | states: default, new-user, error | next: SCR-009, SCR-005, SCR-031, SCR-032, SCR-027, SCR-019 | ACs AC-104, AC-105
Implement each screen from its HTML: same structure/semantics, tokens, copy, responsive behaviour and every listed state (default, empty, loading, error...). Fidelity to the prototype is reviewed by Lens (screens fidelity). If the design must change, stop and report it; do not diverge silently.

## Boundaries
- Files you own: src/api/Spark.Domain/Personalization/HomeFeed.cs, src/api/Spark.Application/Personalization/HomeFeedService.cs, src/api/Spark.Infrastructure/Personalization/HomeFeedConfiguration.cs, src/api/Spark.Infrastructure/Personalization/HomeFeedRepository.cs, src/api/Spark.Api/Personalization/HomeFeedEndpoints.cs, tests/api/Spark.Application.Tests/Personalization/HomeFeedServiceTests.cs, tests/api/Spark.Api.Tests/Personalization/HomeFeedApiTests.cs, src/web/src/pages/Storefront.tsx, src/web/src/pages/Storefront.test.tsx, src/web/src/pages/Home.tsx, src/web/src/pages/Home.test.tsx
- Contracts: docs/blueprint/contracts/catalog.md
- Page designs: -
- Do not edit files owned by other stories; if a change is required, stop and report it (it needs an agreed contract change).

## Protocol (internal bounded loop)
1. `story step --run RUN-2026-12-08-spark-seasonal-packages-platform-01 --story US-032 --step code|test|build|review --result passed|failed --evidence "<cmd + exit code>"` in order; link impl: `link --ac <AC> --impl <path>`; record each AC: `test --ac <AC> ...`.
2. Any failure restarts the loop from code; max 3 failed cycles, then the story and run block for a human.
3. When all four steps passed, the orchestrator runs the accumulated regression suite and `story integrate`.

Context to load: this brief, `kb context --query "Personalized home and full package browse" --limit 5`, the files above. Tier: standard (see model-policy.json storyPipeline).
