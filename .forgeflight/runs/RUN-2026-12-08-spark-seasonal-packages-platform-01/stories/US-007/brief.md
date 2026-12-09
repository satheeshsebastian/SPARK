# Story brief US-007: Catalog items: manage decor items (wreath, garland, lights, centerpiece)

Run: RUN-2026-12-08-spark-seasonal-packages-platform-01 | child instance: sb-us007 | branch/worktree: main
Epic: EP-010 | Use cases: UC-030 | Depends on (integrated): US-003

## Acceptance criteria
- AC-014: Given an authorized Central Admin, When they create or edit a catalog item with SKU, name, category, unit, image and alt text, Then it is saved as a versioned catalog entry and an audit entry is written. (Q21)
- AC-015: Given a catalog item SKU that already exists, When an admin creates another item with the same SKU, Then the API returns 422 `SKU_EXISTS` and nothing is saved.
- AC-016: Given a catalog item used by a published package, When an admin tries to retire it, Then the API returns 409 `ITEM_IN_USE` listing the packages, and the item stays active until the packages are changed. (Q21)

## Screens (the HTML prototype is the visual and behavioural source of truth)
Prototype: docs/designs/prototype/ (flow index: docs/designs/prototype/index.html; design tokens: docs/designs/prototype/tokens.css; design system: docs/designs/prototype/design-system.html; read-only, never edit it from a story)
- SCR-051 Catalog items [Central Admin] docs/designs/prototype/itemsadmin.html | states: default, empty, error | next: SCR-052 | ACs AC-014, AC-015, AC-016
- SCR-052 Edit catalog item [Central Admin] docs/designs/prototype/itemedit.html | states: default, error | next: SCR-055 | ACs AC-014, AC-015, AC-016
Implement each screen from its HTML: same structure/semantics, tokens, copy, responsive behaviour and every listed state (default, empty, loading, error...). Fidelity to the prototype is reviewed by Lens (screens fidelity). If the design must change, stop and report it; do not diverge silently.

## Boundaries
- Files you own: src/api/Spark.Domain/Catalog/CatalogItem.cs, src/api/Spark.Application/Catalog/CatalogItemService.cs, src/api/Spark.Infrastructure/Catalog/CatalogItemConfiguration.cs, src/api/Spark.Infrastructure/Catalog/CatalogItemRepository.cs, src/api/Spark.Api/Catalog/CatalogItemEndpoints.cs, tests/api/Spark.Application.Tests/Catalog/CatalogItemServiceTests.cs, tests/api/Spark.Api.Tests/Catalog/CatalogItemApiTests.cs, src/web/src/admin/Items.tsx, src/web/src/admin/Items.test.tsx, src/web/src/admin/ItemEdit.tsx, src/web/src/admin/ItemEdit.test.tsx
- Contracts: docs/blueprint/contracts/packages.md, docs/blueprint/contracts/admin.md
- Page designs: -
- Do not edit files owned by other stories; if a change is required, stop and report it (it needs an agreed contract change).

## Protocol (internal bounded loop)
1. `story step --run RUN-2026-12-08-spark-seasonal-packages-platform-01 --story US-007 --step code|test|build|review --result passed|failed --evidence "<cmd + exit code>"` in order; link impl: `link --ac <AC> --impl <path>`; record each AC: `test --ac <AC> ...`.
2. Any failure restarts the loop from code; max 3 failed cycles, then the story and run block for a human.
3. When all four steps passed, the orchestrator runs the accumulated regression suite and `story integrate`.

Context to load: this brief, `kb context --query "Catalog items: manage decor items (wreath, garland, lights, centerpiece)" --limit 5`, the files above. Tier: standard (see model-policy.json storyPipeline).
