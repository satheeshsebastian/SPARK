# Story brief US-009: Package administration: parts, items per tier, default rooms, extra-room price, windows, publish and retire

Run: RUN-2026-12-08-spark-seasonal-packages-platform-01 | child instance: sb-us009 | branch/worktree: main
Epic: EP-010 | Use cases: UC-031 | Depends on (integrated): US-007, US-008

## Acceptance criteria
- AC-020: Given an authorized Central Admin, When they create a package for a collection (Fall, Spring, Christmas or Summer) with an Interior part and an Exterior part, Then each part stores its own items, and the package is saved as DRAFT with an audit entry. (Q18, Q19)
- AC-021: Given a package part, When the admin adds catalog items with a quantity and a quality note for each of the three tiers, Then the contents are saved per tier and the package detail later shows the same quantities. (Q21)
- AC-022: Given the Interior part of a package, When the admin sets the default room count N, the maximum rooms, the allowed room types and the extra-room price per tier, Then the values are saved and used by the quote for new orders. (Q20)
- AC-023: Given the Exterior part of a package, When the admin defines areas such as entryway, porch and yard each with its included items, Then the areas are saved and shown to customers; an area may be marked optional with its own price. (Q19)
- AC-024: Given a package, When the admin sets the Interior and Exterior price for each tier, Then the part prices are stored as separate versioned rows and take effect at their effective date. (Q19)
- AC-025: Given a DRAFT package, When the admin publishes it, Then it appears in the catalog only if every enabled part has items for all three tiers, a default room count, an extra-room price, image alt text and a seasonal window; otherwise publishing is refused with the list of missing items.
- AC-026: Given a published package, When the admin retires it, Then it disappears from the catalog and the assistant, new quotes are refused, and existing carts show it as unavailable while confirmed orders and reports still show it.

## Screens (the HTML prototype is the visual and behavioural source of truth)
Prototype: docs/designs/prototype/ (flow index: docs/designs/prototype/index.html; design tokens: docs/designs/prototype/tokens.css; design system: docs/designs/prototype/design-system.html; read-only, never edit it from a story)
- SCR-053 Packages (admin) [Central Admin] docs/designs/prototype/packagesadmin.html | states: default, empty, error | next: SCR-054 | ACs AC-020, AC-021, AC-022, AC-023, AC-024, AC-025, AC-026
- SCR-054 Edit package: parts, items, prices [Central Admin] docs/designs/prototype/packageedit.html | states: default, error | next: SCR-051, SCR-053 | ACs AC-020, AC-021, AC-022, AC-023, AC-024, AC-025, AC-026
Implement each screen from its HTML: same structure/semantics, tokens, copy, responsive behaviour and every listed state (default, empty, loading, error...). Fidelity to the prototype is reviewed by Lens (screens fidelity). If the design must change, stop and report it; do not diverge silently.

## Boundaries
- Files you own: src/api/Spark.Domain/Packages/Package.cs, src/api/Spark.Application/Packages/PackageService.cs, src/api/Spark.Infrastructure/Packages/PackageConfiguration.cs, src/api/Spark.Infrastructure/Packages/PackageRepository.cs, src/api/Spark.Api/Packages/PackageEndpoints.cs, tests/api/Spark.Application.Tests/Packages/PackageServiceTests.cs, tests/api/Spark.Api.Tests/Packages/PackageApiTests.cs, src/web/src/admin/PackagesAdmin.tsx, src/web/src/admin/PackagesAdmin.test.tsx, src/web/src/admin/PackageEdit.tsx, src/web/src/admin/PackageEdit.test.tsx, src/api/Spark.Domain/Packages/PackagePart.cs, src/api/Spark.Domain/Packages/PackageItem.cs, src/api/Spark.Domain/Packages/PackagePartPrice.cs, src/api/Spark.Domain/Packages/ExteriorArea.cs, src/api/Spark.Infrastructure/Persistence/Migrations/Packages/
- Contracts: docs/blueprint/contracts/packages.md, docs/blueprint/contracts/admin.md
- Page designs: -
- Do not edit files owned by other stories; if a change is required, stop and report it (it needs an agreed contract change).

## Protocol (internal bounded loop)
1. `story step --run RUN-2026-12-08-spark-seasonal-packages-platform-01 --story US-009 --step code|test|build|review --result passed|failed --evidence "<cmd + exit code>"` in order; link impl: `link --ac <AC> --impl <path>`; record each AC: `test --ac <AC> ...`.
2. Any failure restarts the loop from code; max 3 failed cycles, then the story and run block for a human.
3. When all four steps passed, the orchestrator runs the accumulated regression suite and `story integrate`.

Context to load: this brief, `kb context --query "Package administration: parts, items per tier, default rooms, extra-room price, windows, publish and retire" --limit 5`, the files above. Tier: standard (see model-policy.json storyPipeline).
