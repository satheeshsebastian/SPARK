# Story brief US-008: Service tiers, categories and add-ons configuration

Run: RUN-2026-12-08-spark-seasonal-packages-platform-01 | child instance: sb-us008 | branch/worktree: main
Epic: EP-010 | Use cases: UC-032 | Depends on (integrated): US-007

## Acceptance criteria
- AC-017: Given an authorized Central Admin, When they configure the Essential, Signature and Premium tiers with name, description and quality rules, Then the tiers are saved and used by new package quotes. (Q21)
- AC-018: Given an authorized Central Admin, When they define an add-on as an optional catalog item with price, maximum quantity and the packages or collections where it is allowed, Then it is offered only for those packages and used by new quotes. (Q21)
- AC-019: Given an authorized Central Admin, When they manage room types and exterior area categories (for example living room, dining room, bedroom, entryway, porch, yard), Then they become selectable in packages and the customer plan builder.

## Screens (the HTML prototype is the visual and behavioural source of truth)
Prototype: docs/designs/prototype/ (flow index: docs/designs/prototype/index.html; design tokens: docs/designs/prototype/tokens.css; design system: docs/designs/prototype/design-system.html; read-only, never edit it from a story)
- SCR-055 Tiers, room types and exterior areas [Central Admin] docs/designs/prototype/tiersadmin.html | states: default, error | next: SCR-056 | ACs AC-017, AC-018, AC-019
- SCR-056 Add-ons (admin) [Central Admin] docs/designs/prototype/addonsadmin.html | states: default, empty | next: SCR-050 | ACs AC-017, AC-018, AC-019
Implement each screen from its HTML: same structure/semantics, tokens, copy, responsive behaviour and every listed state (default, empty, loading, error...). Fidelity to the prototype is reviewed by Lens (screens fidelity). If the design must change, stop and report it; do not diverge silently.

## Boundaries
- Files you own: src/api/Spark.Domain/Catalog/Tier.cs, src/api/Spark.Application/Catalog/TierService.cs, src/api/Spark.Infrastructure/Catalog/TierConfiguration.cs, src/api/Spark.Infrastructure/Catalog/TierRepository.cs, src/api/Spark.Api/Catalog/TierEndpoints.cs, tests/api/Spark.Application.Tests/Catalog/TierServiceTests.cs, tests/api/Spark.Api.Tests/Catalog/TierApiTests.cs, src/web/src/admin/TiersAdmin.tsx, src/web/src/admin/TiersAdmin.test.tsx, src/web/src/admin/AddOnsAdmin.tsx, src/web/src/admin/AddOnsAdmin.test.tsx, src/api/Spark.Domain/Catalog/AddOn.cs, src/api/Spark.Domain/Catalog/RoomType.cs
- Contracts: docs/blueprint/contracts/packages.md, docs/blueprint/contracts/admin.md
- Page designs: -
- Do not edit files owned by other stories; if a change is required, stop and report it (it needs an agreed contract change).

## Protocol (internal bounded loop)
1. `story step --run RUN-2026-12-08-spark-seasonal-packages-platform-01 --story US-008 --step code|test|build|review --result passed|failed --evidence "<cmd + exit code>"` in order; link impl: `link --ac <AC> --impl <path>`; record each AC: `test --ac <AC> ...`.
2. Any failure restarts the loop from code; max 3 failed cycles, then the story and run block for a human.
3. When all four steps passed, the orchestrator runs the accumulated regression suite and `story integrate`.

Context to load: this brief, `kb context --query "Service tiers, categories and add-ons configuration" --limit 5`, the files above. Tier: standard (see model-policy.json storyPipeline).
