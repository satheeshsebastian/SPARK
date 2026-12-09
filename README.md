# SPARK — Seasonal Decorating Platform

Design, book and pay for seasonal home decorating (self or gift). Customers use a responsive React web app and an AI assistant; staff manage designs, prices, promotions, capacity and orders.

Status: **Blueprint rev. 2 registered in RUN-2026-12-08-spark-seasonal-decorating-platform-02; waiting at the confirm gate** (run -01 is superseded, see docs/blueprint/blueprint.md section 11). No application code yet.

Stack (decided): C#/.NET API + React + SQL Server; Azure OpenAI; hosted checkout; US/USD/English.

## Repository layout
| Path | Content |
|---|---|
| `docs/requirements` | verbatim requirement, BRD, assumptions, BMAD dialogue |
| `docs/blueprint` | blueprint, acceptance criteria (87), system design, API contracts, open business decisions |
| `docs/epics`, `docs/use-cases`, `docs/stories` | epics (9), use cases (28), stories (31) + build plan |
| `docs/designs` | page designs / wireframes (design system + 9 page specs) |
| `docs/decisions` | ADR-lite decisions (18) |
| `src/api` | `Spark.Api` (minimal API host), `Spark.Domain`, `Spark.Application`, `Spark.Infrastructure` (EF Core) |
| `src/web` | React + Vite + TypeScript staff/customer web app |
| `tests/api` | `Spark.Api.Tests` (WebApplicationFactory), `Spark.Application.Tests` (xUnit, FluentAssertions, NSubstitute) |
| `.forgeflight` | ForgeFlight run record, audit log, knowledge base |

## Run it
Prerequisites: .NET SDK 10 (`global.json`), Node 22+.

```
# API
dotnet restore Spark.sln
dotnet build Spark.sln --no-restore
dotnet test Spark.sln --no-build --collect:"XPlat Code Coverage"
# set the SQL Server connection string outside source control, then run:
$env:ConnectionStrings__Spark = "Server=...;Database=Spark;User Id=...;Password=...;TrustServerCertificate=True;Connect Timeout=3"
dotnet run --project src/api/Spark.Api          # http://localhost:5145, GET /api/v1/health

# Web (proxies /api to http://localhost:5145)
cd src/web
npm ci
npm run lint && npm run build && npm run test:coverage
npm run dev                                      # System status screen at /admin/status
```

Health: `GET /api/v1/health` returns `{ status: "ok", checks: { sqlServer: "ok" } }` (200), or status `degraded` / `sqlServer: "failing"` with 503 when SQL Server is unreachable (3 s probe timeout). No secrets in the body.

## Extension conventions (later stories only add files)
- **Endpoints**: implement `IEndpointModule` in `Spark.Api`; mapped automatically under `/api/v1`.
- **Application services**: implement `IApplicationService` (plus your interface); registered scoped by assembly scan.
- **Persistence**: add `IEntityTypeConfiguration<T>` classes in `Spark.Infrastructure`; `SparkDbContext` applies them by assembly scan.
- **DB provider** (`Database:Provider`): `SqlServer` (default, production), `InMemory` (tests). Tests use InMemory; real SQL Server success-path connectivity is unverified unless a server is reachable.
- **Web routes**: add `src/web/src/routes/<name>.tsx` exporting `routes: RouteDef[]` (optional `nav` entry for the side navigation); collected via `import.meta.glob`.
- **Design tokens**: `src/web/src/styles/tokens.css` mirrors `docs/designs/prototype/tokens.css`; `app.css` mirrors the prototype `styles.css` (prototype chrome rules are unused).
