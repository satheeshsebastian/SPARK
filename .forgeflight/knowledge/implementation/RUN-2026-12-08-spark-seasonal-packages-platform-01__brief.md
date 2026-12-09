# Story brief US-019: Single cart of package lines grouped by home or recipient

Run: RUN-2026-12-08-spark-seasonal-packages-platform-01 | child instance: sb-us019 | branch/worktree: forgeflight/RUN-2026-12-08-spark-seasonal-packages-platform-01/US-019
Epic: EP-004 | Use cases: UC-010 | Depends on (integrated): US-015, US-014, US-016

## Acceptance criteria
- AC-057: Given one cart, When the customer adds package selections for different homes, seasons, years and gift recipients, Then all are kept in the same cart.
- AC-058: Given a cart with mixed package lines, When the customer switches the grouping, Then lines are grouped by home or by recipient with subtotals.
- AC-059: Given cart lines, When the customer adds, edits or removes a line, Then the cart totals and applied discounts update immediately.
- AC-060: Given a package line in the cart, When the cart renders, Then the line shows package name, season and year, parts taken, tier, room count and types, exterior areas and add-ons, and Edit reopens the configurator with those values. (Q18..Q20)
- AC-061: Given a package in the cart was retired or its window closed after it was added, When the cart renders or checkout starts, Then the line is marked unavailable, excluded from the total, and the customer is asked to remove or replace it.

## Screens (the HTML prototype is the visual and behavioural source of truth)
Prototype: docs/designs/prototype/ (flow index: docs/designs/prototype/index.html; design tokens: docs/designs/prototype/tokens.css; design system: docs/designs/prototype/design-system.html; read-only, never edit it from a story)
- SCR-019 Cart (grouped by home and recipient) [Customer] docs/designs/prototype/cart.html | states: default, empty, error | next: SCR-021, SCR-020, SCR-018 | ACs AC-057, AC-058, AC-059, AC-060, AC-061
Implement each screen from its HTML: same structure/semantics, tokens, copy, responsive behaviour and every listed state (default, empty, loading, error...). Fidelity to the prototype is reviewed by Lens (screens fidelity). If the design must change, stop and report it; do not diverge silently.

## Boundaries
- Files you own: src/api/Spark.Domain/Cart/Cart.cs, src/api/Spark.Application/Cart/CartService.cs, src/api/Spark.Infrastructure/Cart/CartConfiguration.cs, src/api/Spark.Infrastructure/Cart/CartRepository.cs, src/api/Spark.Api/Cart/CartEndpoints.cs, tests/api/Spark.Application.Tests/Cart/CartServiceTests.cs, tests/api/Spark.Api.Tests/Cart/CartApiTests.cs, src/web/src/pages/Cart.tsx, src/web/src/pages/Cart.test.tsx
- Contracts: docs/blueprint/contracts/cart-checkout.md
- Page designs: -
- Do not edit files owned by other stories; if a change is required, stop and report it (it needs an agreed contract change).

## Protocol (internal bounded loop)
1. `story step --run RUN-2026-12-08-spark-seasonal-packages-platform-01 --story US-019 --step code|test|build|review --result passed|failed --evidence "<cmd + exit code>"` in order; link impl: `link --ac <AC> --impl <path>`; record each AC: `test --ac <AC> ...`.
2. Any failure restarts the loop from code; max 3 failed cycles, then the story and run block for a human.
3. When all four steps passed, the orchestrator runs the accumulated regression suite and `story integrate`.

Context to load: this brief, `kb context --query "Single cart of package lines grouped by home or recipient" --limit 5`, the files above. Tier: standard (see model-policy.json storyPipeline).
