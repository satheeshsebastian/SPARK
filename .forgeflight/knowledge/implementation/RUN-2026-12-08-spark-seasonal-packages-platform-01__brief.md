# Story brief US-020: Gift a package with non-refundable terms

Run: RUN-2026-12-08-spark-seasonal-packages-platform-01 | child instance: sb-us020 | branch/worktree: forgeflight/RUN-2026-12-08-spark-seasonal-packages-platform-01/US-020
Epic: EP-004 | Use cases: UC-011 | Depends on (integrated): US-019

## Acceptance criteria
- AC-062: Given a package gift, When the purchaser selects the package, part, tier and room count and enters recipient email, a gift message and a send date and pays, Then the gift is stored with that package selection and the digital gift is sent on the send date. (Q18)
- AC-063: Given service-area restrictions and gift terms exist, When the purchaser starts a gift purchase, Then the restrictions and the "non-refundable once sent" terms are shown before any payment and the terms must be accepted. (Q8)

## Screens (the HTML prototype is the visual and behavioural source of truth)
Prototype: docs/designs/prototype/ (flow index: docs/designs/prototype/index.html; design tokens: docs/designs/prototype/tokens.css; design system: docs/designs/prototype/design-system.html; read-only, never edit it from a story)
- SCR-020 Gift a package [Customer] docs/designs/prototype/gift.html | states: default, error | next: SCR-019 | ACs AC-062, AC-063
Implement each screen from its HTML: same structure/semantics, tokens, copy, responsive behaviour and every listed state (default, empty, loading, error...). Fidelity to the prototype is reviewed by Lens (screens fidelity). If the design must change, stop and report it; do not diverge silently.

## Boundaries
- Files you own: src/api/Spark.Domain/Gifts/Gift.cs, src/api/Spark.Application/Gifts/GiftService.cs, src/api/Spark.Infrastructure/Gifts/GiftConfiguration.cs, src/api/Spark.Infrastructure/Gifts/GiftRepository.cs, src/api/Spark.Api/Gifts/GiftEndpoints.cs, tests/api/Spark.Application.Tests/Gifts/GiftServiceTests.cs, tests/api/Spark.Api.Tests/Gifts/GiftApiTests.cs, src/web/src/pages/GiftPurchase.tsx, src/web/src/pages/GiftPurchase.test.tsx
- Contracts: docs/blueprint/contracts/cart-checkout.md
- Page designs: -
- Do not edit files owned by other stories; if a change is required, stop and report it (it needs an agreed contract change).

## Protocol (internal bounded loop)
1. `story step --run RUN-2026-12-08-spark-seasonal-packages-platform-01 --story US-020 --step code|test|build|review --result passed|failed --evidence "<cmd + exit code>"` in order; link impl: `link --ac <AC> --impl <path>`; record each AC: `test --ac <AC> ...`.
2. Any failure restarts the loop from code; max 3 failed cycles, then the story and run block for a human.
3. When all four steps passed, the orchestrator runs the accumulated regression suite and `story integrate`.

Context to load: this brief, `kb context --query "Gift a package with non-refundable terms" --limit 5`, the files above. Tier: standard (see model-policy.json storyPipeline).
