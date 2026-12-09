# Story brief US-015: Specialty requests and custom quote flag

Run: RUN-2026-12-08-spark-seasonal-packages-platform-01 | child instance: sb-us015 | branch/worktree: main
Epic: EP-002 | Use cases: UC-007 | Depends on (integrated): US-013

## Acceptance criteria
- AC-044: Given a customer submits a specialty décor or accommodation request on a package line, When it is saved, Then the line is flagged as requiring a custom quote and the request is attached to it.
- AC-045: Given a cart line has unconfirmed costs, When the cart or checkout renders, Then those costs are labelled to be quoted, are excluded from the payable total, and the customer must acknowledge before committing.

## Screens (the HTML prototype is the visual and behavioural source of truth)
Prototype: docs/designs/prototype/ (flow index: docs/designs/prototype/index.html; design tokens: docs/designs/prototype/tokens.css; design system: docs/designs/prototype/design-system.html; read-only, never edit it from a story)
- SCR-017 Specialty request (custom quote) [Customer] docs/designs/prototype/specialty.html | states: default, error, loading | next: SCR-019 | ACs AC-044, AC-045
Implement each screen from its HTML: same structure/semantics, tokens, copy, responsive behaviour and every listed state (default, empty, loading, error...). Fidelity to the prototype is reviewed by Lens (screens fidelity). If the design must change, stop and report it; do not diverge silently.

## Boundaries
- Files you own: src/api/Spark.Domain/Plans/SpecialtyRequest.cs, src/api/Spark.Application/Plans/SpecialtyRequestService.cs, src/api/Spark.Infrastructure/Plans/SpecialtyRequestConfiguration.cs, src/api/Spark.Infrastructure/Plans/SpecialtyRequestRepository.cs, src/api/Spark.Api/Plans/SpecialtyRequestEndpoints.cs, tests/api/Spark.Application.Tests/Plans/SpecialtyRequestServiceTests.cs, tests/api/Spark.Api.Tests/Plans/SpecialtyRequestApiTests.cs, src/web/src/pages/Specialty.tsx, src/web/src/pages/Specialty.test.tsx
- Contracts: docs/blueprint/contracts/pricing.md
- Page designs: -
- Do not edit files owned by other stories; if a change is required, stop and report it (it needs an agreed contract change).

## Protocol (internal bounded loop)
1. `story step --run RUN-2026-12-08-spark-seasonal-packages-platform-01 --story US-015 --step code|test|build|review --result passed|failed --evidence "<cmd + exit code>"` in order; link impl: `link --ac <AC> --impl <path>`; record each AC: `test --ac <AC> ...`.
2. Any failure restarts the loop from code; max 3 failed cycles, then the story and run block for a human.
3. When all four steps passed, the orchestrator runs the accumulated regression suite and `story integrate`.

Context to load: this brief, `kb context --query "Specialty requests and custom quote flag" --limit 5`, the files above. Tier: standard (see model-policy.json storyPipeline).
