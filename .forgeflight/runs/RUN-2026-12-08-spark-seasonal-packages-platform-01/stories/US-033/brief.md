# Story brief US-033: Location staff management and change/cancellation request review

Run: RUN-2026-12-08-spark-seasonal-packages-platform-01 | child instance: sb-us033 | branch/worktree: forgeflight/RUN-2026-12-08-spark-seasonal-packages-platform-01/US-033
Epic: EP-005 | Use cases: UC-026, UC-027 | Depends on (integrated): US-024, US-006

## Acceptance criteria
- AC-106: Given a Location Admin, When they create or deactivate a Location Crew Manager for their location, Then it is saved and audited, and they cannot create a Central Admin or staff for another location. (Q9)
- AC-107: Given an OPEN change or cancellation request for an order of Location A, When a Location Admin of A (or a Central Admin) approves or denies it with a reason, Then the status becomes APPROVED/DENIED, the decision is audited, and the customer is emailed and sees the outcome; a Location B admin gets 403. (Q6)
- AC-108: Given an APPROVED cancellation request, When the decision is saved, Then no refund is created automatically and the order shows a "refund pending admin review" flag for admins with `refund.issue`. (Q6, Q7)

## Screens (the HTML prototype is the visual and behavioural source of truth)
Prototype: docs/designs/prototype/ (flow index: docs/designs/prototype/index.html; design tokens: docs/designs/prototype/tokens.css; design system: docs/designs/prototype/design-system.html; read-only, never edit it from a story)
- SCR-049 Location staff [Location staff / Central Admin] docs/designs/prototype/staffmgmt.html | states: default, error | next: SCR-061 | ACs AC-106, AC-107, AC-108
- SCR-044 Change and cancel review [Location staff / Central Admin] docs/designs/prototype/changereview.html | states: default, approved, empty, forbidden, loading | next: SCR-041 | ACs AC-106, AC-107, AC-108
Implement each screen from its HTML: same structure/semantics, tokens, copy, responsive behaviour and every listed state (default, empty, loading, error...). Fidelity to the prototype is reviewed by Lens (screens fidelity). If the design must change, stop and report it; do not diverge silently.

## Boundaries
- Files you own: src/api/Spark.Domain/Staffing/StaffAccount.cs, src/api/Spark.Application/Staffing/StaffAccountService.cs, src/api/Spark.Infrastructure/Staffing/StaffAccountConfiguration.cs, src/api/Spark.Infrastructure/Staffing/StaffAccountRepository.cs, src/api/Spark.Api/Staffing/StaffAccountEndpoints.cs, tests/api/Spark.Application.Tests/Staffing/StaffAccountServiceTests.cs, tests/api/Spark.Api.Tests/Staffing/StaffAccountApiTests.cs, src/web/src/admin/StaffMgmt.tsx, src/web/src/admin/StaffMgmt.test.tsx, src/web/src/admin/ChangeReview.tsx, src/web/src/admin/ChangeReview.test.tsx
- Contracts: docs/blueprint/contracts/orders.md, docs/blueprint/contracts/admin.md
- Page designs: -
- Do not edit files owned by other stories; if a change is required, stop and report it (it needs an agreed contract change).

## Protocol (internal bounded loop)
1. `story step --run RUN-2026-12-08-spark-seasonal-packages-platform-01 --story US-033 --step code|test|build|review --result passed|failed --evidence "<cmd + exit code>"` in order; link impl: `link --ac <AC> --impl <path>`; record each AC: `test --ac <AC> ...`.
2. Any failure restarts the loop from code; max 3 failed cycles, then the story and run block for a human.
3. When all four steps passed, the orchestrator runs the accumulated regression suite and `story integrate`.

Context to load: this brief, `kb context --query "Location staff management and change/cancellation request review" --limit 5`, the files above. Tier: standard (see model-policy.json storyPipeline).
