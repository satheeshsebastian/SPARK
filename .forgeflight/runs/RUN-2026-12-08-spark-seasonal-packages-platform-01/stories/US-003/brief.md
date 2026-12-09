# Story brief US-003: Role- and location-based access, customer/staff separation

Run: RUN-2026-12-08-spark-seasonal-packages-platform-01 | child instance: sb-us003 | branch/worktree: main
Epic: EP-008 | Use cases: UC-021 | Depends on (integrated): US-002

## Acceptance criteria
- AC-005: Given a signed-in customer token, When it requests any staff endpoint, Then the API returns 403 and no staff data.
- AC-006: Given a staff user with the Location Crew Manager role, When they attempt a refund, a price change, a package change or a discount/loyalty rule change, Then the action is denied with 403 and the denial is logged. (Q7, Q9)

## Screens (the HTML prototype is the visual and behavioural source of truth)
Prototype: docs/designs/prototype/ (flow index: docs/designs/prototype/index.html; design tokens: docs/designs/prototype/tokens.css; design system: docs/designs/prototype/design-system.html; read-only, never edit it from a story)
- SCR-037 Staff sign-in [Staff] docs/designs/prototype/staffsignin.html | states: default, error, forbidden | next: SCR-038, SCR-003 | ACs AC-005, AC-006
- SCR-061 Roles and permissions [Central Admin] docs/designs/prototype/roles.html | states: default, forbidden | next: - | ACs AC-005, AC-006
Implement each screen from its HTML: same structure/semantics, tokens, copy, responsive behaviour and every listed state (default, empty, loading, error...). Fidelity to the prototype is reviewed by Lens (screens fidelity). If the design must change, stop and report it; do not diverge silently.

## Boundaries
- Files you own: src/api/Spark.Domain/Authorization/StaffRole.cs, src/api/Spark.Application/Authorization/StaffRoleService.cs, src/api/Spark.Infrastructure/Authorization/StaffRoleConfiguration.cs, src/api/Spark.Infrastructure/Authorization/StaffRoleRepository.cs, src/api/Spark.Api/Authorization/StaffRoleEndpoints.cs, tests/api/Spark.Application.Tests/Authorization/StaffRoleServiceTests.cs, tests/api/Spark.Api.Tests/Authorization/StaffRoleApiTests.cs, src/web/src/admin/StaffSignIn.tsx, src/web/src/admin/StaffSignIn.test.tsx, src/web/src/admin/Roles.tsx, src/web/src/admin/Roles.test.tsx
- Contracts: docs/blueprint/contracts/identity.md
- Page designs: -
- Do not edit files owned by other stories; if a change is required, stop and report it (it needs an agreed contract change).

## Protocol (internal bounded loop)
1. `story step --run RUN-2026-12-08-spark-seasonal-packages-platform-01 --story US-003 --step code|test|build|review --result passed|failed --evidence "<cmd + exit code>"` in order; link impl: `link --ac <AC> --impl <path>`; record each AC: `test --ac <AC> ...`.
2. Any failure restarts the loop from code; max 3 failed cycles, then the story and run block for a human.
3. When all four steps passed, the orchestrator runs the accumulated regression suite and `story integrate`.

Context to load: this brief, `kb context --query "Role- and location-based access, customer/staff separation" --limit 5`, the files above. Tier: standard (see model-policy.json storyPipeline).
