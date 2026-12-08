# Intake — SPARK Seasonal Packages Platform

Run: RUN-2026-12-08-spark-seasonal-packages-platform-01 (gated, app scale, path new, UI yes). Clean rerun after runs -01, -02, -03 were removed (commit 9840949); the old outputs are archived outside the repo.

Requirement: [docs/requirements/requirement.md](../../../docs/requirements/requirement.md), clarified so that the business sells seasonal packages (Interior part + Exterior part, catalog items with quantities, room rules, tiers, add-ons).
BMAD dialogue: 21 human-answered questions (Q1..Q17 reused, Q18..Q21 new for packages), recorded via `bmad record`.
Knowledge base: read (0 active entries; clean start).
Path: new. Scale: app (epics, use cases, stories, page designs). UI: yes (HTML prototype required before the gate).
Stack decided by the human: C#/.NET API, React, SQL Server, Azure OpenAI.
