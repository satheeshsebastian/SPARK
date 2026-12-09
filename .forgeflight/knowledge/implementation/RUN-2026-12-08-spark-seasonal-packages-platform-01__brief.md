# Story brief US-021: Checkout validation, sales tax and itemized summary

Run: RUN-2026-12-08-spark-seasonal-packages-platform-01 | child instance: sb-us021 | branch/worktree: forgeflight/RUN-2026-12-08-spark-seasonal-packages-platform-01/US-021
Epic: EP-004 | Use cases: UC-013 | Depends on (integrated): US-019, US-018

## Acceptance criteria
- AC-064: Given a cart at checkout, When checkout starts, Then availability (per location), dates, package status, prices, promotions and sales tax are revalidated on the server and any change is shown before payment.
- AC-065: Given a validated cart, When the order summary renders, Then it itemizes each package line by part, extra rooms and add-ons, subtotal, each discount (with a "cap applied" note when the cap binds), points applied, sales tax from the tax service, fees and the total due, in USD. (Q10, Q12)
- AC-066: Given a plan spanning several seasons or years, When checkout renders, Then the payment schedule and renewal terms are shown and must be accepted before payment. (Q5)
- AC-067: Given the tax service is unavailable or times out, When checkout is validated, Then checkout is blocked with a retry message, no estimated tax is used, and no order or hold beyond the validation window is created. (Q10, ASSUMPTION-007)
- AC-068: Given an address and a cart, When tax is requested, Then the tax-service request contains the service address and taxable line amounts and the response is stored in the order snapshot. (Q10)

## Screens (the HTML prototype is the visual and behavioural source of truth)
Prototype: docs/designs/prototype/ (flow index: docs/designs/prototype/index.html; design tokens: docs/designs/prototype/tokens.css; design system: docs/designs/prototype/design-system.html; read-only, never edit it from a story)
- SCR-021 Checkout [Customer] docs/designs/prototype/checkout.html | states: default, changed, taxerror, loading | next: SCR-022, SCR-023 | ACs AC-064, AC-065, AC-066, AC-067, AC-068
Implement each screen from its HTML: same structure/semantics, tokens, copy, responsive behaviour and every listed state (default, empty, loading, error...). Fidelity to the prototype is reviewed by Lens (screens fidelity). If the design must change, stop and report it; do not diverge silently.

## Boundaries
- Files you own: src/api/Spark.Domain/Checkout/CheckoutValidation.cs, src/api/Spark.Application/Checkout/CheckoutValidationService.cs, src/api/Spark.Infrastructure/Checkout/CheckoutValidationConfiguration.cs, src/api/Spark.Infrastructure/Checkout/CheckoutValidationRepository.cs, src/api/Spark.Api/Checkout/CheckoutValidationEndpoints.cs, tests/api/Spark.Application.Tests/Checkout/CheckoutValidationServiceTests.cs, tests/api/Spark.Api.Tests/Checkout/CheckoutValidationApiTests.cs, src/web/src/pages/Checkout.tsx, src/web/src/pages/Checkout.test.tsx, src/api/Spark.Application/Checkout/ITaxService.cs
- Contracts: docs/blueprint/contracts/cart-checkout.md
- Page designs: -
- Do not edit files owned by other stories; if a change is required, stop and report it (it needs an agreed contract change).

## Protocol (internal bounded loop)
1. `story step --run RUN-2026-12-08-spark-seasonal-packages-platform-01 --story US-021 --step code|test|build|review --result passed|failed --evidence "<cmd + exit code>"` in order; link impl: `link --ac <AC> --impl <path>`; record each AC: `test --ac <AC> ...`.
2. Any failure restarts the loop from code; max 3 failed cycles, then the story and run block for a human.
3. When all four steps passed, the orchestrator runs the accumulated regression suite and `story integrate`.

Context to load: this brief, `kb context --query "Checkout validation, sales tax and itemized summary" --limit 5`, the files above. Tier: standard (see model-policy.json storyPipeline).
