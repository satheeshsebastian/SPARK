# Intake — SPARK Seasonal Decorating Platform

- Run ID: RUN-2026-12-08-spark-seasonal-decorating-platform-01
- Mode: gated, scale app
- Date: 2026-12-08

## Requirement (verbatim)
See `docs/requirements/requirement.md` (verbatim copy of the submitted requirement).

## Requirement IDs
- REQ-001: Seasonal decorating platform: customers design, book and pay for seasonal home decorating (self or gift) via a responsive React web app and an AI assistant; staff manage catalog, pricing, promotions, capacity and orders; with security, privacy and accessibility.

## Repository conventions read
Target repo `satheeshsebastian/SPARK` was empty (cloned to `C:\Capgemini\Source Code\SPARK`). No stack detected, no CONTRIBUTING/AGENTS. KB context read (`kb context`): no prior entries. Blueprint decides the stack (user stated React web app). Workspace ForgeFlight `.github/copilot-instructions.md` applies to the toolkit, not to this product.

## New vs change
new — evidence: target repo is empty; KB has no related requirements.

## Stage plan
| Stage | Run? | Skip reason |
|---|---|---|
| blueprint | yes | |
| forge | yes | after confirm gate approval |
| probe | yes | |
| lens | yes | |
| launch | yes | |

## Assumptions (reversible, documented)
- A-1: Greenfield; stack proposed in Blueprint (TypeScript/Node API, React + Vite web, PostgreSQL), reversible until gate approval.
- A-2: Single-country, single-currency (USD) launch; one tax region model with configurable rates.
- A-3: Payments via an external hosted-checkout provider (PCI scope stays with provider); provider choice is an open business decision.
- A-4: AI assistant uses an external LLM behind a server-side tool layer that calls the same pricing/catalog services; provider is an open decision.
- A-5: All business numbers (tier prices, discount limits, points rates, capacity, policies) are configuration, not code; placeholders are seed data only.
- A-6: Customer-facing English only at launch.

## Open questions (only scope/contract/permission/sensitive-data/production changes block)
- none blocking the gate; business decisions listed in blueprint section "Open business decisions" need owner input before launch, not before the design gate.
