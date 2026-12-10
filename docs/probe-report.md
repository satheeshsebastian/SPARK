# Probe report - RUN-2026-12-08-spark-seasonal-packages-platform-01 (2026-12-10)

Real command results on main at the final integrated state (34/34 stories):

| Check | Command | Result |
|---|---|---|
| .NET build | `dotnet build Spark.sln` | 0 warnings, 0 errors |
| .NET tests | `dotnet test Spark.sln --collect:"XPlat Code Coverage"` | Application 740/740, Api 372/372 |
| .NET coverage (coverlet) | cobertura | Application-side line 95.27% / branch 80.46%; Api line 94.01% / branch 71.69% (assembly mapping by report order, not labelled) |
| Web lint | `npm run lint` (eslint) | exit 0 |
| Web type check + build | `npm run build` (tsc -b && vite build) | exit 0 (chunk-size warning only) |
| Web tests | `vitest run --coverage` | 67 files, 695/695 (after Lens rework; coverage figures from the pre-rework run: stmts 92.26%); stmts 92.26%, branch 85.54%, funcs 92.41%, lines 95.19% |
| a11y tests (tests/web) | `npm test` | 8/8 |
| Dependency audit | `npm audit --omit=dev`; `dotnet list package --vulnerable` | 0 vulnerabilities |
| ACs | run status | all ACs passed with linked tests |

Flakiness (reported, not hidden): `Confirmation.test.tsx` "shows pending then confirmed" (pollMs=10) failed on
about 3 of 7 full web runs under load; passes alone and on rerun. One transient Application test failure once
(not reproduced). The final clean full run had zero failures.

Not verified: real SQL Server (EF InMemory only), real Azure OpenAI, payment provider, email delivery, real browser
E2E, load/performance, CI workflow execution on GitHub.

Post-Lens-rework rerun (2026-12-10): dotnet 740+372 clean x2 (one transient Application test failure in one regression run, not reproduced in 6 reruns, test not identified), web 695/695, lint 0, build 0, a11y 8/8.
