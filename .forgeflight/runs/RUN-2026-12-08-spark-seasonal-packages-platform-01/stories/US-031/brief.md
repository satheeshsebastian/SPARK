# Story brief US-031: Privacy: encryption, log hygiene, export and delete

Run: RUN-2026-12-08-spark-seasonal-packages-platform-01 | child instance: sb-us031 | branch/worktree: main
Epic: EP-008 | Use cases: UC-023 | Depends on (integrated): US-004

## Acceptance criteria
- AC-102: Given customer profile, address and preference data, When stored and transmitted, Then it is encrypted in transit and at rest and excluded from application logs.
- AC-103: Given a signed-in customer, When they request their data export or account deletion, Then the request is honored per policy and one customer can never read another customer's data.

## Screens (the HTML prototype is the visual and behavioural source of truth)
Prototype: docs/designs/prototype/ (flow index: docs/designs/prototype/index.html; design tokens: docs/designs/prototype/tokens.css; design system: docs/designs/prototype/design-system.html; read-only, never edit it from a story)
- SCR-035 Privacy and data [Customer] docs/designs/prototype/privacy.html | states: default, error, loading | next: - | ACs AC-102, AC-103
Implement each screen from its HTML: same structure/semantics, tokens, copy, responsive behaviour and every listed state (default, empty, loading, error...). Fidelity to the prototype is reviewed by Lens (screens fidelity). If the design must change, stop and report it; do not diverge silently.

## Boundaries
- Files you own: src/api/Spark.Domain/Privacy/DataSubject.cs, src/api/Spark.Application/Privacy/DataSubjectService.cs, src/api/Spark.Infrastructure/Privacy/DataSubjectConfiguration.cs, src/api/Spark.Infrastructure/Privacy/DataSubjectRepository.cs, src/api/Spark.Api/Privacy/DataSubjectEndpoints.cs, tests/api/Spark.Application.Tests/Privacy/DataSubjectServiceTests.cs, tests/api/Spark.Api.Tests/Privacy/DataSubjectApiTests.cs, src/web/src/pages/PrivacyData.tsx, src/web/src/pages/PrivacyData.test.tsx
- Contracts: docs/blueprint/contracts/identity.md
- Page designs: -
- Do not edit files owned by other stories; if a change is required, stop and report it (it needs an agreed contract change).

## Protocol (internal bounded loop)
1. `story step --run RUN-2026-12-08-spark-seasonal-packages-platform-01 --story US-031 --step code|test|build|review --result passed|failed --evidence "<cmd + exit code>"` in order; link impl: `link --ac <AC> --impl <path>`; record each AC: `test --ac <AC> ...`.
2. Any failure restarts the loop from code; max 3 failed cycles, then the story and run block for a human.
3. When all four steps passed, the orchestrator runs the accumulated regression suite and `story integrate`.

Context to load: this brief, `kb context --query "Privacy: encryption, log hygiene, export and delete" --limit 5`, the files above. Tier: standard (see model-policy.json storyPipeline).
