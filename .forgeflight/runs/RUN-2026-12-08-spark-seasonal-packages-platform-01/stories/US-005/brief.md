# Story brief US-005: Decorating preferences

Run: RUN-2026-12-08-spark-seasonal-packages-platform-01 | child instance: sb-us005 | branch/worktree: main
Epic: EP-001 | Use cases: UC-002 | Depends on (integrated): US-004

## Acceptance criteria
- AC-010: Given a customer sets room types, favorite styles, colors and special requests, When they save, Then the preferences persist and can be updated at any time.

## Screens (the HTML prototype is the visual and behavioural source of truth)
Prototype: docs/designs/prototype/ (flow index: docs/designs/prototype/index.html; design tokens: docs/designs/prototype/tokens.css; design system: docs/designs/prototype/design-system.html; read-only, never edit it from a story)
- SCR-007 Account: preferences [Customer] docs/designs/prototype/preferences.html | states: default, loading, error | next: SCR-035 | ACs AC-010
Implement each screen from its HTML: same structure/semantics, tokens, copy, responsive behaviour and every listed state (default, empty, loading, error...). Fidelity to the prototype is reviewed by Lens (screens fidelity). If the design must change, stop and report it; do not diverge silently.

## Boundaries
- Files you own: src/api/Spark.Domain/Customers/Preference.cs, src/api/Spark.Application/Customers/PreferenceService.cs, src/api/Spark.Infrastructure/Customers/PreferenceConfiguration.cs, src/api/Spark.Infrastructure/Customers/PreferenceRepository.cs, src/api/Spark.Api/Customers/PreferenceEndpoints.cs, tests/api/Spark.Application.Tests/Customers/PreferenceServiceTests.cs, tests/api/Spark.Api.Tests/Customers/PreferenceApiTests.cs, src/web/src/pages/Preferences.tsx, src/web/src/pages/Preferences.test.tsx
- Contracts: docs/blueprint/contracts/identity.md
- Page designs: -
- Do not edit files owned by other stories; if a change is required, stop and report it (it needs an agreed contract change).

## Protocol (internal bounded loop)
1. `story step --run RUN-2026-12-08-spark-seasonal-packages-platform-01 --story US-005 --step code|test|build|review --result passed|failed --evidence "<cmd + exit code>"` in order; link impl: `link --ac <AC> --impl <path>`; record each AC: `test --ac <AC> ...`.
2. Any failure restarts the loop from code; max 3 failed cycles, then the story and run block for a human.
3. When all four steps passed, the orchestrator runs the accumulated regression suite and `story integrate`.

Context to load: this brief, `kb context --query "Decorating preferences" --limit 5`, the files above. Tier: standard (see model-policy.json storyPipeline).
