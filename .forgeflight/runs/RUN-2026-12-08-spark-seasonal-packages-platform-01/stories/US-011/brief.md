# Story brief US-011: Package catalog, gallery filters and package detail with contents per tier

Run: RUN-2026-12-08-spark-seasonal-packages-platform-01 | child instance: sb-us011 | branch/worktree: main
Epic: EP-002 | Use cases: UC-006 | Depends on (integrated): US-009, US-010

## Acceptance criteria
- AC-028: Given published packages in the four collections, When a customer opens the package catalog, Then packages are grouped by collection with name, image, starting price per part and tiers, and only packages inside an open booking window are bookable. (Q18)
- AC-029: Given published packages and their images, When the customer filters the gallery by season, room type, exterior area and style, Then only matching packages show with a result count.
- AC-030: Given a customer opens a package, When the detail view loads, Then it shows the Interior and Exterior parts, each with its items and quantities for the selected tier, the default room count, the extra-room price, add-ons and restrictions, and every image has descriptive alt text. (Q19, Q21)
- AC-031: Given the package detail view, When the customer switches between Essential, Signature and Premium, Then the item quantities, quality notes and part prices update to that tier without a page reload. (Q21)

## Screens (the HTML prototype is the visual and behavioural source of truth)
Prototype: docs/designs/prototype/ (flow index: docs/designs/prototype/index.html; design tokens: docs/designs/prototype/tokens.css; design system: docs/designs/prototype/design-system.html; read-only, never edit it from a story)
- SCR-009 Package catalog [Customer] docs/designs/prototype/packages.html | states: default, empty, loading, error | next: SCR-010, SCR-011 | ACs AC-028, AC-029, AC-030, AC-031
- SCR-010 Gallery: what each package includes [Customer] docs/designs/prototype/gallery.html | states: default, empty, loading | next: SCR-011, SCR-009 | ACs AC-028, AC-029, AC-030, AC-031
- SCR-011 Package detail: interior and exterior contents [Customer] docs/designs/prototype/packagedetail.html | states: default, retired, loading, error | next: SCR-012, SCR-020, SCR-013 | ACs AC-028, AC-029, AC-030, AC-031
Implement each screen from its HTML: same structure/semantics, tokens, copy, responsive behaviour and every listed state (default, empty, loading, error...). Fidelity to the prototype is reviewed by Lens (screens fidelity). If the design must change, stop and report it; do not diverge silently.

## Boundaries
- Files you own: src/api/Spark.Domain/Catalog/PackageCatalog.cs, src/api/Spark.Application/Catalog/PackageCatalogService.cs, src/api/Spark.Infrastructure/Catalog/PackageCatalogConfiguration.cs, src/api/Spark.Infrastructure/Catalog/PackageCatalogRepository.cs, src/api/Spark.Api/Catalog/PackageCatalogEndpoints.cs, tests/api/Spark.Application.Tests/Catalog/PackageCatalogServiceTests.cs, tests/api/Spark.Api.Tests/Catalog/PackageCatalogApiTests.cs, src/web/src/pages/Packages.tsx, src/web/src/pages/Packages.test.tsx, src/web/src/pages/Gallery.tsx, src/web/src/pages/Gallery.test.tsx, src/web/src/pages/PackageDetail.tsx, src/web/src/pages/PackageDetail.test.tsx
- Contracts: docs/blueprint/contracts/catalog.md, docs/blueprint/contracts/packages.md
- Page designs: -
- Do not edit files owned by other stories; if a change is required, stop and report it (it needs an agreed contract change).

## Protocol (internal bounded loop)
1. `story step --run RUN-2026-12-08-spark-seasonal-packages-platform-01 --story US-011 --step code|test|build|review --result passed|failed --evidence "<cmd + exit code>"` in order; link impl: `link --ac <AC> --impl <path>`; record each AC: `test --ac <AC> ...`.
2. Any failure restarts the loop from code; max 3 failed cycles, then the story and run block for a human.
3. When all four steps passed, the orchestrator runs the accumulated regression suite and `story integrate`.

Context to load: this brief, `kb context --query "Package catalog, gallery filters and package detail with contents per tier" --limit 5`, the files above. Tier: standard (see model-policy.json storyPipeline).
