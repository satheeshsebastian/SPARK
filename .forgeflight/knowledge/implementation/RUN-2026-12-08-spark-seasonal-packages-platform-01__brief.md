# Story brief US-034: Pay in full or installments, opt-in auto-renew, failed-installment handling

Run: RUN-2026-12-08-spark-seasonal-packages-platform-01 | child instance: sb-us034 | branch/worktree: forgeflight/RUN-2026-12-08-spark-seasonal-packages-platform-01/US-034
Epic: EP-004 | Use cases: UC-028 | Depends on (integrated): US-022, US-021

## Acceptance criteria
- AC-109: Given a cart eligible for installments, When checkout renders, Then the customer can choose "pay in full" or "installments", sees the total due now and the complete schedule for each option before paying. (Q5)
- AC-110: Given an installment plan over several seasons/years, When the schedule is generated, Then installment amounts (including tax) sum exactly to the order total, due dates fall before each service season, and rounding remainder goes to the first installment.
- AC-111: Given the customer ticks opt-in auto-renew (default unticked) with renewal terms displayed, When the order is confirmed, Then consent (timestamp, terms version) is stored; without the tick no renewal is created; the customer can revoke it before the next charge. (Q5, ASSUMPTION-010)
- AC-112: Given a scheduled installment charge fails, When the job runs, Then the installment becomes PAST_DUE, the customer is emailed, a staff queue item is created for the order's location, and the order is not auto-cancelled. (ASSUMPTION-009)

## Screens (the HTML prototype is the visual and behavioural source of truth)
Prototype: docs/designs/prototype/ (flow index: docs/designs/prototype/index.html; design tokens: docs/designs/prototype/tokens.css; design system: docs/designs/prototype/design-system.html; read-only, never edit it from a story)
- SCR-022 Payment options [Customer] docs/designs/prototype/payoptions.html | states: default, error, loading | next: SCR-023, SCR-030 | ACs AC-109, AC-110, AC-111, AC-112
- SCR-030 Installment schedule and auto-renew [Customer] docs/designs/prototype/installments.html | states: default, pastdue, revoked, loading | next: SCR-023 | ACs AC-109, AC-110, AC-111, AC-112
- SCR-046 Past-due installments [Location staff / Central Admin] docs/designs/prototype/pastdueq.html | states: default, empty | next: SCR-042 | ACs AC-109, AC-110, AC-111, AC-112
Implement each screen from its HTML: same structure/semantics, tokens, copy, responsive behaviour and every listed state (default, empty, loading, error...). Fidelity to the prototype is reviewed by Lens (screens fidelity). If the design must change, stop and report it; do not diverge silently.

## Boundaries
- Files you own: src/api/Spark.Domain/Payments/InstallmentPlan.cs, src/api/Spark.Application/Payments/InstallmentPlanService.cs, src/api/Spark.Infrastructure/Payments/InstallmentPlanConfiguration.cs, src/api/Spark.Infrastructure/Payments/InstallmentPlanRepository.cs, src/api/Spark.Api/Payments/InstallmentPlanEndpoints.cs, tests/api/Spark.Application.Tests/Payments/InstallmentPlanServiceTests.cs, tests/api/Spark.Api.Tests/Payments/InstallmentPlanApiTests.cs, src/web/src/pages/PayOptions.tsx, src/web/src/pages/PayOptions.test.tsx, src/web/src/pages/Installments.tsx, src/web/src/pages/Installments.test.tsx, src/web/src/admin/PastDueQueue.tsx, src/web/src/admin/PastDueQueue.test.tsx
- Contracts: docs/blueprint/contracts/cart-checkout.md
- Page designs: -
- Do not edit files owned by other stories; if a change is required, stop and report it (it needs an agreed contract change).

## Protocol (internal bounded loop)
1. `story step --run RUN-2026-12-08-spark-seasonal-packages-platform-01 --story US-034 --step code|test|build|review --result passed|failed --evidence "<cmd + exit code>"` in order; link impl: `link --ac <AC> --impl <path>`; record each AC: `test --ac <AC> ...`.
2. Any failure restarts the loop from code; max 3 failed cycles, then the story and run block for a human.
3. When all four steps passed, the orchestrator runs the accumulated regression suite and `story integrate`.

Context to load: this brief, `kb context --query "Pay in full or installments, opt-in auto-renew, failed-installment handling" --limit 5`, the files above. Tier: standard (see model-policy.json storyPipeline).
