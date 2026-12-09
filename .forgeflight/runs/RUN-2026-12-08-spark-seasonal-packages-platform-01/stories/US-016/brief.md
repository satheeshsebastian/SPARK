# Story brief US-016: Discount engine: all eligible stack up to a cap

Run: RUN-2026-12-08-spark-seasonal-packages-platform-01 | child instance: sb-us016 | branch/worktree: main
Epic: EP-003 | Use cases: UC-008 | Depends on (integrated): US-014

## Acceptance criteria
- AC-046: Given first-time, multi-season, multi-year and multi-home discount rules, When a cart of package lines qualifies, Then each applied discount is shown by name with its savings amount before payment.
- AC-047: Given eligibility and expiration rules, When a cart is priced, Then only eligible unexpired discounts apply and all of them stack (no exclusivity groups). (Q12)
- AC-048: Given the same cart of package lines, When it is priced through the storefront and through the assistant, Then the totals and applied discounts are identical.
- AC-049: Given eligible discounts whose sum exceeds the configured cap, When a cart is priced, Then the total discount equals the cap, reduction applies in ascending rule priority, each discount shows its actual savings, and a "cap applied" flag is returned; with the cap raised the full stack applies. (Q12)

## Screens (the HTML prototype is the visual and behavioural source of truth)
Prototype: docs/designs/prototype/ (flow index: docs/designs/prototype/index.html; design tokens: docs/designs/prototype/tokens.css; design system: docs/designs/prototype/design-system.html; read-only, never edit it from a story)
- SCR-018 Price summary and discounts [Customer] docs/designs/prototype/pricingsum.html | states: default, error | next: SCR-019, SCR-021 | ACs AC-046, AC-047, AC-048, AC-049
Implement each screen from its HTML: same structure/semantics, tokens, copy, responsive behaviour and every listed state (default, empty, loading, error...). Fidelity to the prototype is reviewed by Lens (screens fidelity). If the design must change, stop and report it; do not diverge silently.

## Boundaries
- Files you own: src/api/Spark.Domain/Pricing/DiscountRule.cs, src/api/Spark.Application/Pricing/DiscountRuleService.cs, src/api/Spark.Infrastructure/Pricing/DiscountRuleConfiguration.cs, src/api/Spark.Infrastructure/Pricing/DiscountRuleRepository.cs, src/api/Spark.Api/Pricing/DiscountRuleEndpoints.cs, tests/api/Spark.Application.Tests/Pricing/DiscountRuleServiceTests.cs, tests/api/Spark.Api.Tests/Pricing/DiscountRuleApiTests.cs, src/web/src/pages/PricingSummary.tsx, src/web/src/pages/PricingSummary.test.tsx, src/api/Spark.Application/Pricing/DiscountEngine.cs
- Contracts: docs/blueprint/contracts/pricing.md
- Page designs: -
- Do not edit files owned by other stories; if a change is required, stop and report it (it needs an agreed contract change).

## Protocol (internal bounded loop)
1. `story step --run RUN-2026-12-08-spark-seasonal-packages-platform-01 --story US-016 --step code|test|build|review --result passed|failed --evidence "<cmd + exit code>"` in order; link impl: `link --ac <AC> --impl <path>`; record each AC: `test --ac <AC> ...`.
2. Any failure restarts the loop from code; max 3 failed cycles, then the story and run block for a human.
3. When all four steps passed, the orchestrator runs the accumulated regression suite and `story integrate`.

Context to load: this brief, `kb context --query "Discount engine: all eligible stack up to a cap" --limit 5`, the files above. Tier: standard (see model-policy.json storyPipeline).
