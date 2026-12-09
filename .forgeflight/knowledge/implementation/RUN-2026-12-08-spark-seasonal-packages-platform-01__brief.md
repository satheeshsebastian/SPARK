# Story brief US-017: Tier-based loyalty points ledger and redemption

Run: RUN-2026-12-08-spark-seasonal-packages-platform-01 | child instance: sb-us017 | branch/worktree: main
Epic: EP-003 | Use cases: UC-009 | Depends on (integrated): US-016

## Acceptance criteria
- AC-050: Given an eligible order line whose service is marked complete, When completion is recorded, Then points = eligible amount x the configured earn rate of that line's service tier are credited to the loyalty ledger and shown on the order. (Q11)
- AC-051: Given a customer with enough points, When they redeem points for an eligible reward or discount, Then the balance decreases and the points redeemed are shown on the order.
- AC-052: Given an order with points earned or redeemed, When a refund is processed, Then earned points are reversed and redeemed points are restored in the ledger.
- AC-053: Given a signed-in customer, When they open loyalty, Then the current balance and dated activity history are shown.
- AC-054: Given the same eligible amount in Essential, Signature and Premium lines with configured rates, When points are computed, Then a higher tier never earns fewer points than a lower tier, and changing a tier rate affects only orders completed after its effective date. (Q11)

## Screens (the HTML prototype is the visual and behavioural source of truth)
Prototype: docs/designs/prototype/ (flow index: docs/designs/prototype/index.html; design tokens: docs/designs/prototype/tokens.css; design system: docs/designs/prototype/design-system.html; read-only, never edit it from a story)
- SCR-031 Loyalty points [Customer] docs/designs/prototype/loyalty.html | states: default, empty, loading, error | next: SCR-018 | ACs AC-050, AC-051, AC-052, AC-053, AC-054
Implement each screen from its HTML: same structure/semantics, tokens, copy, responsive behaviour and every listed state (default, empty, loading, error...). Fidelity to the prototype is reviewed by Lens (screens fidelity). If the design must change, stop and report it; do not diverge silently.

## Boundaries
- Files you own: src/api/Spark.Domain/Loyalty/LoyaltyLedger.cs, src/api/Spark.Application/Loyalty/LoyaltyLedgerService.cs, src/api/Spark.Infrastructure/Loyalty/LoyaltyLedgerConfiguration.cs, src/api/Spark.Infrastructure/Loyalty/LoyaltyLedgerRepository.cs, src/api/Spark.Api/Loyalty/LoyaltyLedgerEndpoints.cs, tests/api/Spark.Application.Tests/Loyalty/LoyaltyLedgerServiceTests.cs, tests/api/Spark.Api.Tests/Loyalty/LoyaltyLedgerApiTests.cs, src/web/src/pages/Loyalty.tsx, src/web/src/pages/Loyalty.test.tsx
- Contracts: docs/blueprint/contracts/pricing.md
- Page designs: -
- Do not edit files owned by other stories; if a change is required, stop and report it (it needs an agreed contract change).

## Protocol (internal bounded loop)
1. `story step --run RUN-2026-12-08-spark-seasonal-packages-platform-01 --story US-017 --step code|test|build|review --result passed|failed --evidence "<cmd + exit code>"` in order; link impl: `link --ac <AC> --impl <path>`; record each AC: `test --ac <AC> ...`.
2. Any failure restarts the loop from code; max 3 failed cycles, then the story and run block for a human.
3. When all four steps passed, the orchestrator runs the accumulated regression suite and `story integrate`.

Context to load: this brief, `kb context --query "Tier-based loyalty points ledger and redemption" --limit 5`, the files above. Tier: standard (see model-policy.json storyPipeline).
