# BMAD brainstorming and clarification dialogue — SPARK

Run: RUN-2026-12-08-spark-seasonal-decorating-platform-03 (gated, app scale; supersedes -01 and -02, which lacked the HTML UX prototype). Date: 2026-12-08.
Conducted by the orchestrator with the human in the main conversation (ask_user) during run -01 and re-recorded unchanged in run -02, and re-recorded in run -03 with two added UX answers (Q16, Q17) (`bmad record`, by "SPARK business owner (human, answered via orchestrator)"). Answers are the human's verified decisions; none were assumed. Question numbers are stable and cited by the BRD (BRD-2026-12-08-spark-seasonal-decorating-platform) and by `docs/decisions/decisions.md`.

## Brainstorming

Q1: Who are the primary customers?
A: Residential homeowners only (B2C).

Q2: What is the business scale and model?
A: A single business, multi-state, with multiple crews / franchise locations.

Q3: How are multiple locations handled?
A: Per-location crews: capacity, service areas and staff are scoped to a location; central admin sees all.

Q9: Which account types and staff roles exist?
A: A single customer account type. Staff roles: Location Crew Manager, Location Admin, Central Admin.

Q11: What is the loyalty model?
A: Tier-based earning (a higher service tier earns more points). Rates are configurable placeholders.

Q16: Visual direction?
A: Warm, festive, premium home-lifestyle look with seasonal accent colors per collection (Fall/Spring/Christmas/Summer).

## Motivation

Q15: What success metrics matter?
A: Revenue and bookings only.

Q12: How do discounts combine?
A: All eligible discounts stack up to a configurable cap.

Q5: How are multi-year plans charged?
A: Both options at checkout: pay in full upfront, or a per-season/per-year installment schedule with opt-in auto-renew.

## Acceptance

Q6: What is the cancellation and change policy?
A: All cancellations and changes are requests reviewed by staff.

Q7: Who issues refunds?
A: Admin-only refunds.

Q8: What happens to gifts that are never redeemed?
A: Gifts are non-refundable once sent.

## Definition

Q4: What is the payment approach?
A: Hosted checkout by a provider (Stripe Checkout / PayPal / Adyen); this keeps the platform out of PCI scope.

Q10: What are the geography, currency, language and tax boundaries?
A: US only, USD, English; sales tax via a tax service.

Q13: What is the backend stack?
A: C#/.NET API + React + SQL Server. This CHANGES the previous TypeScript/Node/PostgreSQL assumption.

Q14: Which LLM provider powers the assistant?
A: Azure OpenAI.

Q17: Which device first?
A: Mobile-first but fully responsive (phone/tablet/desktop).
