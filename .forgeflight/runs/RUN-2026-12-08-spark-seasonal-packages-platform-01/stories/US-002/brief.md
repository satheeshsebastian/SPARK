# Story brief US-002: Register and sign in

Run: RUN-2026-12-08-spark-seasonal-packages-platform-01 | child instance: sb-us002 | branch/worktree: main
Epic: EP-001 | Use cases: UC-001 | Depends on (integrated): US-001

## Acceptance criteria
- AC-002: Given a visitor submits a valid email and a compliant password, When they register, Then a customer account is created and a verification email is queued.
- AC-003: Given a registered customer enters valid credentials, When they sign in, Then a session starts and they land on the personalized home page.
- AC-004: Given five consecutive failed sign-in attempts for one account, When a sixth attempt is made, Then it is throttled and the response shows a generic message that does not reveal whether the email exists.

## Screens (the HTML prototype is the visual and behavioural source of truth)
Prototype: docs/designs/prototype/ (flow index: docs/designs/prototype/index.html; design tokens: docs/designs/prototype/tokens.css; design system: docs/designs/prototype/design-system.html; read-only, never edit it from a story)
- SCR-002 Create account [Customer] docs/designs/prototype/register.html | states: default, error, success | next: SCR-003 | ACs AC-002, AC-003, AC-004
- SCR-003 Sign in [Customer] docs/designs/prototype/signin.html | states: default, error, locked, loading | next: SCR-004, SCR-037 | ACs AC-002, AC-003, AC-004
Implement each screen from its HTML: same structure/semantics, tokens, copy, responsive behaviour and every listed state (default, empty, loading, error...). Fidelity to the prototype is reviewed by Lens (screens fidelity). If the design must change, stop and report it; do not diverge silently.

## Boundaries
- Files you own: src/api/Spark.Domain/Identity/Account.cs, src/api/Spark.Application/Identity/AccountService.cs, src/api/Spark.Infrastructure/Identity/AccountConfiguration.cs, src/api/Spark.Infrastructure/Identity/AccountRepository.cs, src/api/Spark.Api/Identity/AccountEndpoints.cs, tests/api/Spark.Application.Tests/Identity/AccountServiceTests.cs, tests/api/Spark.Api.Tests/Identity/AccountApiTests.cs, src/web/src/pages/Register.tsx, src/web/src/pages/Register.test.tsx, src/web/src/pages/SignIn.tsx, src/web/src/pages/SignIn.test.tsx
- Contracts: docs/blueprint/contracts/identity.md
- Page designs: -
- Do not edit files owned by other stories; if a change is required, stop and report it (it needs an agreed contract change).

## Protocol (internal bounded loop)
1. `story step --run RUN-2026-12-08-spark-seasonal-packages-platform-01 --story US-002 --step code|test|build|review --result passed|failed --evidence "<cmd + exit code>"` in order; link impl: `link --ac <AC> --impl <path>`; record each AC: `test --ac <AC> ...`.
2. Any failure restarts the loop from code; max 3 failed cycles, then the story and run block for a human.
3. When all four steps passed, the orchestrator runs the accumulated regression suite and `story integrate`.

Context to load: this brief, `kb context --query "Register and sign in" --limit 5`, the files above. Tier: standard (see model-policy.json storyPipeline).
