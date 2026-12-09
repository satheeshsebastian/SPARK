# Story brief US-022: Hosted payment, order finalization and package snapshot

Run: RUN-2026-12-08-spark-seasonal-packages-platform-01 | child instance: sb-us022 | branch/worktree: forgeflight/RUN-2026-12-08-spark-seasonal-packages-platform-01/US-022
Epic: EP-004 | Use cases: UC-013 | Depends on (integrated): US-021

## Acceptance criteria
- AC-069: Given the customer pays on the provider hosted page, When the provider's signed webhook confirms payment, Then the order is finalized and a receipt with booking summary is emailed.
- AC-070: Given a payment fails or is abandoned, When the checkout session ends, Then no order is finalized and held capacity is released.
- AC-071: Given any checkout, When requests and logs are inspected, Then no card number or security code is received, stored or logged by the platform.
- AC-072: Given the pay-in-full option, When the webhook confirms payment, Then the order is CONFIRMED with schedule = one payment; given the installments option, Then it is CONFIRMED after the first installment and the provider's saved payment method is stored by token only. (Q4, Q5)
- AC-073: Given payment is confirmed for an order, When the order is finalized, Then each line stores an immutable snapshot of its package version: parts taken, tier, rooms and room types, exterior areas, every item with quantity and quality note, add-ons, unit prices, discounts and tax. (Q18, Q21)
- AC-074: Given a confirmed order, When an admin later edits the package items, quantities, prices, default rooms or extra-room price, or retires the package, Then the order, its receipt and its booking summary show the original snapshot unchanged.

## Screens (the HTML prototype is the visual and behavioural source of truth)
Prototype: docs/designs/prototype/ (flow index: docs/designs/prototype/index.html; design tokens: docs/designs/prototype/tokens.css; design system: docs/designs/prototype/design-system.html; read-only, never edit it from a story)
- SCR-023 Hosted payment (provider page) [Customer] docs/designs/prototype/hosted.html | states: default, loading | next: SCR-024, SCR-025 | ACs AC-069, AC-070, AC-071, AC-072, AC-073, AC-074
- SCR-024 Order confirmation [Customer] docs/designs/prototype/confirmation.html | states: default, pending, error | next: SCR-027 | ACs AC-069, AC-070, AC-071, AC-072, AC-073, AC-074
- SCR-025 Payment failed [Customer] docs/designs/prototype/payfail.html | states: failed, abandoned | next: SCR-021, SCR-019 | ACs AC-069, AC-070, AC-071, AC-072, AC-073, AC-074
Implement each screen from its HTML: same structure/semantics, tokens, copy, responsive behaviour and every listed state (default, empty, loading, error...). Fidelity to the prototype is reviewed by Lens (screens fidelity). If the design must change, stop and report it; do not diverge silently.

## Boundaries
- Files you own: src/api/Spark.Domain/Payments/PaymentSession.cs, src/api/Spark.Application/Payments/PaymentSessionService.cs, src/api/Spark.Infrastructure/Payments/PaymentSessionConfiguration.cs, src/api/Spark.Infrastructure/Payments/PaymentSessionRepository.cs, src/api/Spark.Api/Payments/PaymentSessionEndpoints.cs, tests/api/Spark.Application.Tests/Payments/PaymentSessionServiceTests.cs, tests/api/Spark.Api.Tests/Payments/PaymentSessionApiTests.cs, src/web/src/pages/HostedPayment.tsx, src/web/src/pages/HostedPayment.test.tsx, src/web/src/pages/Confirmation.tsx, src/web/src/pages/Confirmation.test.tsx, src/web/src/pages/PaymentFailed.tsx, src/web/src/pages/PaymentFailed.test.tsx, src/api/Spark.Domain/Orders/OrderSnapshot.cs, src/api/Spark.Application/Payments/IPaymentProvider.cs, src/api/Spark.Api/Payments/WebhookEndpoints.cs
- Contracts: docs/blueprint/contracts/cart-checkout.md, docs/blueprint/contracts/orders.md
- Page designs: -
- Do not edit files owned by other stories; if a change is required, stop and report it (it needs an agreed contract change).

## Protocol (internal bounded loop)
1. `story step --run RUN-2026-12-08-spark-seasonal-packages-platform-01 --story US-022 --step code|test|build|review --result passed|failed --evidence "<cmd + exit code>"` in order; link impl: `link --ac <AC> --impl <path>`; record each AC: `test --ac <AC> ...`.
2. Any failure restarts the loop from code; max 3 failed cycles, then the story and run block for a human.
3. When all four steps passed, the orchestrator runs the accumulated regression suite and `story integrate`.

Context to load: this brief, `kb context --query "Hosted payment, order finalization and package snapshot" --limit 5`, the files above. Tier: standard (see model-policy.json storyPipeline).
