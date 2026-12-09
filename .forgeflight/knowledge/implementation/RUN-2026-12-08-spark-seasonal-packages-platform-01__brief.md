# Story brief US-024: Order history, tracking, package snapshot and change/cancellation requests

Run: RUN-2026-12-08-spark-seasonal-packages-platform-01 | child instance: sb-us024 | branch/worktree: forgeflight/RUN-2026-12-08-spark-seasonal-packages-platform-01/US-024
Epic: EP-005 | Use cases: UC-014 | Depends on (integrated): US-022

## Acceptance criteria
- AC-077: Given a signed-in customer with orders, When they open order history, Then each order shows its current service status and booking summary.
- AC-078: Given an order line for a package, When the customer opens order detail, Then it lists the snapshot contents: parts taken, tier, rooms and room types, exterior areas, items with quantities and add-ons, exactly as purchased. (Q21)
- AC-079: Given an order, When the customer submits a change or cancellation request, Then the request is created with status OPEN, the order is unchanged, the customer is told that staff will review it, and it appears in the queue of the order's location. (Q6)

## Screens (the HTML prototype is the visual and behavioural source of truth)
Prototype: docs/designs/prototype/ (flow index: docs/designs/prototype/index.html; design tokens: docs/designs/prototype/tokens.css; design system: docs/designs/prototype/design-system.html; read-only, never edit it from a story)
- SCR-027 Orders [Customer] docs/designs/prototype/orders.html | states: default, empty, loading, error | next: SCR-028, SCR-031 | ACs AC-077, AC-078, AC-079
- SCR-028 Order detail with package snapshot [Customer] docs/designs/prototype/orderdetail.html | states: default, loading | next: SCR-029 | ACs AC-077, AC-078, AC-079
- SCR-029 Request change or cancellation [Customer] docs/designs/prototype/changerequest.html | states: default, submitted, error | next: SCR-027 | ACs AC-077, AC-078, AC-079
Implement each screen from its HTML: same structure/semantics, tokens, copy, responsive behaviour and every listed state (default, empty, loading, error...). Fidelity to the prototype is reviewed by Lens (screens fidelity). If the design must change, stop and report it; do not diverge silently.

## Boundaries
- Files you own: src/api/Spark.Domain/Orders/Order.cs, src/api/Spark.Application/Orders/OrderService.cs, src/api/Spark.Infrastructure/Orders/OrderConfiguration.cs, src/api/Spark.Infrastructure/Orders/OrderRepository.cs, src/api/Spark.Api/Orders/OrderEndpoints.cs, tests/api/Spark.Application.Tests/Orders/OrderServiceTests.cs, tests/api/Spark.Api.Tests/Orders/OrderApiTests.cs, src/web/src/pages/Orders.tsx, src/web/src/pages/Orders.test.tsx, src/web/src/pages/OrderDetail.tsx, src/web/src/pages/OrderDetail.test.tsx, src/web/src/pages/ChangeRequest.tsx, src/web/src/pages/ChangeRequest.test.tsx, src/api/Spark.Domain/Orders/ChangeRequest.cs
- Contracts: docs/blueprint/contracts/orders.md
- Page designs: -
- Do not edit files owned by other stories; if a change is required, stop and report it (it needs an agreed contract change).

## Protocol (internal bounded loop)
1. `story step --run RUN-2026-12-08-spark-seasonal-packages-platform-01 --story US-024 --step code|test|build|review --result passed|failed --evidence "<cmd + exit code>"` in order; link impl: `link --ac <AC> --impl <path>`; record each AC: `test --ac <AC> ...`.
2. Any failure restarts the loop from code; max 3 failed cycles, then the story and run block for a human.
3. When all four steps passed, the orchestrator runs the accumulated regression suite and `story integrate`.

Context to load: this brief, `kb context --query "Order history, tracking, package snapshot and change/cancellation requests" --limit 5`, the files above. Tier: standard (see model-policy.json storyPipeline).
