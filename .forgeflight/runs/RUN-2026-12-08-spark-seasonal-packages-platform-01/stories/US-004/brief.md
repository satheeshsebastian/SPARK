# Story brief US-004: Profile and multiple US homes

Run: RUN-2026-12-08-spark-seasonal-packages-platform-01 | child instance: sb-us004 | branch/worktree: main
Epic: EP-001 | Use cases: UC-002 | Depends on (integrated): US-002

## Acceptance criteria
- AC-007: Given a signed-in customer edits contact details, When they save, Then the new values persist and display after reload.
- AC-008: Given a customer adds a US home with address, home type and size, When they save, Then the home appears in the list and can be edited or removed; a non-US country or state is rejected with a field error. (Q10)
- AC-009: Given a customer has several homes, When they select a home in any flow, Then only that home is used for the package selections being configured.

## Screens (the HTML prototype is the visual and behavioural source of truth)
Prototype: docs/designs/prototype/ (flow index: docs/designs/prototype/index.html; design tokens: docs/designs/prototype/tokens.css; design system: docs/designs/prototype/design-system.html; read-only, never edit it from a story)
- SCR-005 Account: contact details [Customer] docs/designs/prototype/profile.html | states: default, loading, error | next: SCR-006, SCR-007 | ACs AC-007, AC-008, AC-009
- SCR-006 Account: homes [Customer] docs/designs/prototype/homes.html | states: default, empty, error, loading | next: SCR-008 | ACs AC-007, AC-008, AC-009
Implement each screen from its HTML: same structure/semantics, tokens, copy, responsive behaviour and every listed state (default, empty, loading, error...). Fidelity to the prototype is reviewed by Lens (screens fidelity). If the design must change, stop and report it; do not diverge silently.

## Boundaries
- Files you own: src/api/Spark.Domain/Customers/CustomerProfile.cs, src/api/Spark.Application/Customers/CustomerProfileService.cs, src/api/Spark.Infrastructure/Customers/CustomerProfileConfiguration.cs, src/api/Spark.Infrastructure/Customers/CustomerProfileRepository.cs, src/api/Spark.Api/Customers/CustomerProfileEndpoints.cs, tests/api/Spark.Application.Tests/Customers/CustomerProfileServiceTests.cs, tests/api/Spark.Api.Tests/Customers/CustomerProfileApiTests.cs, src/web/src/pages/Profile.tsx, src/web/src/pages/Profile.test.tsx, src/web/src/pages/Homes.tsx, src/web/src/pages/Homes.test.tsx
- Contracts: docs/blueprint/contracts/identity.md
- Page designs: -
- Do not edit files owned by other stories; if a change is required, stop and report it (it needs an agreed contract change).

## Protocol (internal bounded loop)
1. `story step --run RUN-2026-12-08-spark-seasonal-packages-platform-01 --story US-004 --step code|test|build|review --result passed|failed --evidence "<cmd + exit code>"` in order; link impl: `link --ac <AC> --impl <path>`; record each AC: `test --ac <AC> ...`.
2. Any failure restarts the loop from code; max 3 failed cycles, then the story and run block for a human.
3. When all four steps passed, the orchestrator runs the accumulated regression suite and `story integrate`.

Context to load: this brief, `kb context --query "Profile and multiple US homes" --limit 5`, the files above. Tier: standard (see model-policy.json storyPipeline).
