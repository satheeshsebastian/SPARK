# Story brief US-001: .NET solution, React app, CI and health check with SQL Server connectivity

Run: RUN-2026-12-08-spark-seasonal-packages-platform-01 | child instance: sb-us001 | branch/worktree: main
Epic: EP-008 | Use cases: UC-024 | Depends on (integrated): -

## Acceptance criteria
- AC-001: Given a fresh checkout, When `dotnet restore/build/test` and the web `npm ci/build/test` run, Then the API and web app build and `GET /api/v1/health` returns status ok with a SQL Server connectivity check. (Q13)

## Screens (the HTML prototype is the visual and behavioural source of truth)
Prototype: docs/designs/prototype/ (flow index: docs/designs/prototype/index.html; design tokens: docs/designs/prototype/tokens.css; design system: docs/designs/prototype/design-system.html; read-only, never edit it from a story)
- SCR-040 System status [Location staff / Central Admin] docs/designs/prototype/sysstatus.html | states: default, degraded, loading | next: - | ACs AC-001
Implement each screen from its HTML: same structure/semantics, tokens, copy, responsive behaviour and every listed state (default, empty, loading, error...). Fidelity to the prototype is reviewed by Lens (screens fidelity). If the design must change, stop and report it; do not diverge silently.

## Boundaries
- Files you own: Spark.sln, global.json, Directory.Build.props, src/api/Spark.Api/Spark.Api.csproj, src/api/Spark.Api/Program.cs, src/api/Spark.Api/Health/HealthEndpoints.cs, src/api/Spark.Domain/Spark.Domain.csproj, src/api/Spark.Application/Spark.Application.csproj, src/api/Spark.Infrastructure/Spark.Infrastructure.csproj, src/api/Spark.Infrastructure/Persistence/SparkDbContext.cs, src/web/package.json, src/web/vite.config.ts, src/web/src/main.tsx, .github/workflows/ci.yml, tests/api/Spark.Api.Tests/Spark.Api.Tests.csproj, tests/api/Spark.Api.Tests/Health/HealthEndpointTests.cs, src/web/src/admin/SystemStatus.tsx, src/web/src/admin/SystemStatus.test.tsx
- Contracts: docs/blueprint/contracts/platform.md
- Page designs: -
- Do not edit files owned by other stories; if a change is required, stop and report it (it needs an agreed contract change).

## Protocol (internal bounded loop)
1. `story step --run RUN-2026-12-08-spark-seasonal-packages-platform-01 --story US-001 --step code|test|build|review --result passed|failed --evidence "<cmd + exit code>"` in order; link impl: `link --ac <AC> --impl <path>`; record each AC: `test --ac <AC> ...`.
2. Any failure restarts the loop from code; max 3 failed cycles, then the story and run block for a human.
3. When all four steps passed, the orchestrator runs the accumulated regression suite and `story integrate`.

Context to load: this brief, `kb context --query ".NET solution, React app, CI and health check with SQL Server connectivity" --limit 5`, the files above. Tier: standard (see model-policy.json storyPipeline).
