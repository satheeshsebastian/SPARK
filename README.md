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
| `src/api`, `src/web`, `tests` | implementation (built after gate approval) |
| `.forgeflight` | ForgeFlight run record, audit log, knowledge base |
