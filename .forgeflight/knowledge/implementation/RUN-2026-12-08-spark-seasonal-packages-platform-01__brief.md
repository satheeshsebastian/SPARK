# Story brief US-029: Reporting: revenue and bookings by location, season and package

Run: RUN-2026-12-08-spark-seasonal-packages-platform-01 | child instance: sb-us029 | branch/worktree: forgeflight/RUN-2026-12-08-spark-seasonal-packages-platform-01/US-029
Epic: EP-007 | Use cases: UC-020, UC-033 | Depends on (integrated): US-022, US-017, US-016, US-006, US-009

## Acceptance criteria
- AC-095: Given bookings, orders, refunds and loyalty data exist, When staff open reports with a date range, Then they show revenue (net of refunds) and confirmed bookings by season and by location, plus discount usage, gift redemptions and loyalty activity as supporting tables; Location roles see only their location. (Q15)
- AC-096: Given the reporting dashboard, When a Central Admin opens it, Then headline measures are only revenue and bookings with per-location breakdown, and totals reconcile to orders and refunds. (Q15)
- AC-097: Given confirmed orders with package snapshots, When staff open the package report for a date range, Then revenue (net of refunds) and bookings are listed per package, per part (Interior, Exterior, both) and per tier, add-on revenue is shown separately, retired packages still appear, and totals reconcile to the headline revenue and bookings. (Q15, Q19)

## Screens (the HTML prototype is the visual and behavioural source of truth)
Prototype: docs/designs/prototype/ (flow index: docs/designs/prototype/index.html; design tokens: docs/designs/prototype/tokens.css; design system: docs/designs/prototype/design-system.html; read-only, never edit it from a story)
- SCR-038 Reports: revenue and bookings [Location staff / Central Admin] docs/designs/prototype/reports.html | states: default, empty, loading | next: SCR-039, SCR-053, SCR-057, SCR-047, SCR-041, SCR-045, SCR-050 | ACs AC-095, AC-096, AC-097
- SCR-039 Reports by package [Location staff / Central Admin] docs/designs/prototype/reportpackages.html | states: default, empty | next: SCR-040 | ACs AC-095, AC-096, AC-097
Implement each screen from its HTML: same structure/semantics, tokens, copy, responsive behaviour and every listed state (default, empty, loading, error...). Fidelity to the prototype is reviewed by Lens (screens fidelity). If the design must change, stop and report it; do not diverge silently.

## Boundaries
- Files you own: src/api/Spark.Domain/Reporting/RevenueReport.cs, src/api/Spark.Application/Reporting/RevenueReportService.cs, src/api/Spark.Infrastructure/Reporting/RevenueReportConfiguration.cs, src/api/Spark.Infrastructure/Reporting/RevenueReportRepository.cs, src/api/Spark.Api/Reporting/RevenueReportEndpoints.cs, tests/api/Spark.Application.Tests/Reporting/RevenueReportServiceTests.cs, tests/api/Spark.Api.Tests/Reporting/RevenueReportApiTests.cs, src/web/src/admin/Reports.tsx, src/web/src/admin/Reports.test.tsx, src/web/src/admin/ReportPackages.tsx, src/web/src/admin/ReportPackages.test.tsx, src/api/Spark.Domain/Reporting/PackageReport.cs
- Contracts: docs/blueprint/contracts/admin.md
- Page designs: -
- Do not edit files owned by other stories; if a change is required, stop and report it (it needs an agreed contract change).

## Protocol (internal bounded loop)
1. `story step --run RUN-2026-12-08-spark-seasonal-packages-platform-01 --story US-029 --step code|test|build|review --result passed|failed --evidence "<cmd + exit code>"` in order; link impl: `link --ac <AC> --impl <path>`; record each AC: `test --ac <AC> ...`.
2. Any failure restarts the loop from code; max 3 failed cycles, then the story and run block for a human.
3. When all four steps passed, the orchestrator runs the accumulated regression suite and `story integrate`.

Context to load: this brief, `kb context --query "Reporting: revenue and bookings by location, season and package" --limit 5`, the files above. Tier: standard (see model-policy.json storyPipeline).
