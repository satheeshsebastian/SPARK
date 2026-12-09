# Story brief US-014: Tier and add-on selection with live package pricing

Run: RUN-2026-12-08-spark-seasonal-packages-platform-01 | child instance: sb-us014 | branch/worktree: main
Epic: EP-003 | Use cases: UC-008 | Depends on (integrated): US-013

## Acceptance criteria
- AC-040: Given the tiers Essential, Signature and Premium are configured, When the customer views them for a package part, Then each tier lists its item quantities, quality notes and inclusions. (Q21)
- AC-041: Given add-ons allowed for the package, When the customer adds an add-on with a quantity, Then it is priced separately from the package parts, shown as its own line, and rejected above its maximum quantity. (Q21)
- AC-042: Given a configured plan line, When the part selection, room count, room types, exterior areas, tier or add-ons change, Then the itemized price (Interior, extra rooms, Exterior, add-ons) is recalculated and displayed with the new total in USD. (Q19, Q20)
- AC-043: Given any selection, When the server prices it, Then price = selected part tier prices + extra rooms x extra-room price + add-ons, every figure is computed only by the server pricing engine, and the same selection always returns the same price. (Q19, Q20)

## Screens (the HTML prototype is the visual and behavioural source of truth)
Prototype: docs/designs/prototype/ (flow index: docs/designs/prototype/index.html; design tokens: docs/designs/prototype/tokens.css; design system: docs/designs/prototype/design-system.html; read-only, never edit it from a story)
- SCR-015 Service tier: items per tier [Customer] docs/designs/prototype/tiers.html | states: default, loading | next: SCR-016 | ACs AC-040, AC-041, AC-042, AC-043
- SCR-016 Add-ons [Customer] docs/designs/prototype/addons.html | states: default, empty | next: SCR-018 | ACs AC-040, AC-041, AC-042, AC-043
Implement each screen from its HTML: same structure/semantics, tokens, copy, responsive behaviour and every listed state (default, empty, loading, error...). Fidelity to the prototype is reviewed by Lens (screens fidelity). If the design must change, stop and report it; do not diverge silently.

## Boundaries
- Files you own: src/api/Spark.Domain/Pricing/QuoteCalculator.cs, src/api/Spark.Application/Pricing/QuoteCalculatorService.cs, src/api/Spark.Infrastructure/Pricing/QuoteCalculatorConfiguration.cs, src/api/Spark.Infrastructure/Pricing/QuoteCalculatorRepository.cs, src/api/Spark.Api/Pricing/QuoteCalculatorEndpoints.cs, tests/api/Spark.Application.Tests/Pricing/QuoteCalculatorServiceTests.cs, tests/api/Spark.Api.Tests/Pricing/QuoteCalculatorApiTests.cs, src/web/src/components/TierComparison.tsx, src/web/src/components/TierComparison.test.tsx, src/web/src/pages/PlanTiers.tsx, src/web/src/pages/PlanTiers.test.tsx, src/web/src/pages/PlanAddOns.tsx, src/web/src/pages/PlanAddOns.test.tsx, src/api/Spark.Domain/Pricing/PackageQuote.cs
- Contracts: docs/blueprint/contracts/pricing.md, docs/blueprint/contracts/packages.md
- Page designs: -
- Do not edit files owned by other stories; if a change is required, stop and report it (it needs an agreed contract change).

## Protocol (internal bounded loop)
1. `story step --run RUN-2026-12-08-spark-seasonal-packages-platform-01 --story US-014 --step code|test|build|review --result passed|failed --evidence "<cmd + exit code>"` in order; link impl: `link --ac <AC> --impl <path>`; record each AC: `test --ac <AC> ...`.
2. Any failure restarts the loop from code; max 3 failed cycles, then the story and run block for a human.
3. When all four steps passed, the orchestrator runs the accumulated regression suite and `story integrate`.

Context to load: this brief, `kb context --query "Tier and add-on selection with live package pricing" --limit 5`, the files above. Tier: standard (see model-policy.json storyPipeline).
