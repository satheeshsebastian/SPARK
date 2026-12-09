# Story brief US-023: Gift redemption by recipient

Run: RUN-2026-12-08-spark-seasonal-packages-platform-01 | child instance: sb-us023 | branch/worktree: forgeflight/RUN-2026-12-08-spark-seasonal-packages-platform-01/US-023
Epic: EP-004 | Use cases: UC-012 | Depends on (integrated): US-020, US-022, US-018

## Acceptance criteria
- AC-075: Given a recipient opens a valid gift link, When they confirm a US service address inside a location's service area, choose the room types of the gifted package if it has an Interior part, and choose an available date of that location, Then a booking is created for the gift at that location. (Q18, Q20)
- AC-076: Given an invalid, expired or already redeemed gift link, When it is opened, Then an error is shown and no booking is created.

## Screens (the HTML prototype is the visual and behavioural source of truth)
Prototype: docs/designs/prototype/ (flow index: docs/designs/prototype/index.html; design tokens: docs/designs/prototype/tokens.css; design system: docs/designs/prototype/design-system.html; read-only, never edit it from a story)
- SCR-026 Redeem a gift [Gift recipient] docs/designs/prototype/giftredeem.html | states: default, invalid, outofarea, loading | next: SCR-008 | ACs AC-075, AC-076
Implement each screen from its HTML: same structure/semantics, tokens, copy, responsive behaviour and every listed state (default, empty, loading, error...). Fidelity to the prototype is reviewed by Lens (screens fidelity). If the design must change, stop and report it; do not diverge silently.

## Boundaries
- Files you own: src/api/Spark.Domain/Gifts/GiftRedemption.cs, src/api/Spark.Application/Gifts/GiftRedemptionService.cs, src/api/Spark.Infrastructure/Gifts/GiftRedemptionConfiguration.cs, src/api/Spark.Infrastructure/Gifts/GiftRedemptionRepository.cs, src/api/Spark.Api/Gifts/GiftRedemptionEndpoints.cs, tests/api/Spark.Application.Tests/Gifts/GiftRedemptionServiceTests.cs, tests/api/Spark.Api.Tests/Gifts/GiftRedemptionApiTests.cs, src/web/src/pages/GiftRedeem.tsx, src/web/src/pages/GiftRedeem.test.tsx
- Contracts: docs/blueprint/contracts/cart-checkout.md
- Page designs: -
- Do not edit files owned by other stories; if a change is required, stop and report it (it needs an agreed contract change).

## Protocol (internal bounded loop)
1. `story step --run RUN-2026-12-08-spark-seasonal-packages-platform-01 --story US-023 --step code|test|build|review --result passed|failed --evidence "<cmd + exit code>"` in order; link impl: `link --ac <AC> --impl <path>`; record each AC: `test --ac <AC> ...`.
2. Any failure restarts the loop from code; max 3 failed cycles, then the story and run block for a human.
3. When all four steps passed, the orchestrator runs the accumulated regression suite and `story integrate`.

Context to load: this brief, `kb context --query "Gift redemption by recipient" --limit 5`, the files above. Tier: standard (see model-policy.json storyPipeline).
