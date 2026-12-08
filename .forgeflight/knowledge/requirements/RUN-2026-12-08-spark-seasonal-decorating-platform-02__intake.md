# Intake — SPARK Seasonal Decorating Platform

- Run ID: RUN-2026-12-08-spark-seasonal-decorating-platform-02 (gated, scale app, path new)
- Date: 2026-12-08
- Supersedes: RUN-2026-12-08-spark-seasonal-decorating-platform-01 (human authorized a fresh run, option (a): the old record was append-only and held rev. 1 data: 68 ACs, 28 stories, TypeScript paths, old role names)

## Requirement (verbatim)
See `docs/requirements/requirement.md` (verbatim copy of the submitted requirement). Business requirements document: `docs/requirements/brd.md`.

## Requirement IDs
- REQ-001: SPARK seasonal decorating platform, rev. 2 (see run record text), with all rev. 2 decisions from the BMAD dialogue.

## BMAD dialogue
Already completed with the human (15 Q/A, answered by the SPARK business owner via the orchestrator): `docs/requirements/bmad-dialogue.md`. It is recorded in this run with `bmad record` unchanged in its answers; no answers were assumed by the agent.

## Repository conventions read
Target repo `satheeshsebastian/SPARK` cloned to `C:\Capgemini\Source Code\SPARK`; rev. 2 docs committed locally (2a6c2f9), not pushed. Stack decided by the human (Q13): C#/.NET API + React + SQL Server. KB context read at intake (`kb context`); entries that exist are for run -01 (superseded) and are not reused as authoritative.

## New vs change
new — greenfield: the repository has no application code (`src`, `tests` hold only placeholders).

## Stage plan
| Stage | Run? | Skip reason |
|---|---|---|
| blueprint | yes | |
| forge | yes | only after the confirm gate is approved |
| probe | yes | |
| lens | yes | |
| launch | yes | |

## Assumptions (reversible, documented)
ASSUMPTION-001..021 in `docs/requirements/assumptions.md` (all business numbers are configuration, not code).

## Open questions
Remaining business inputs are listed in `docs/blueprint/open-decisions.md` (O-1..O-21); none blocks the design gate except O-17, which is to be confirmed at the gate.
