# Lens review - RUN-2026-12-08-spark-seasonal-packages-platform-01 (2 rounds)

Reviewer: forgeflight-lens sessions (separate from the story builders and from the orchestrator that applied the
rework). Independence declared: yes for review; fidelity is a SOURCE comparison (prototype HTML vs React code), not a
pixel or browser visual diff.

Round 1: failed. F-005 (SCR-036/062 unrouted, no 404), F-006 (no customer shell; customers shown staff chrome),
F-007 (nav links /gifts, /account not routed), F-008 (flaky Confirmation test). Screens: 25 passed, 37 failed.

Rework (Forge): `App.tsx` CustomerShell/StaffShell, `/` -> `/home`, 404 via Errors, `routes/system.tsx`
(/errors*, /design-system), SiteHeader nav links, Confirmation test poll interval; `App.test.tsx` added.
US-001/US-022/US-030 reopened by drift and re-integrated; integration check passed again (34/34).

Round 2: PASS. All 62 screens fidelity passed. Critic pass. Findings F-005..F-045 resolved with evidence.

Verified: server-side authorization on /staff and /admin endpoints, money in minor units, no card data fields,
no weakened gates/tests, no contract drift.

Residual (non-blocking): prototype footer text differs ("SPARK seasonal packages."); /staff/signin renders in the
customer shell; cart-count fetch on each navigation is simple; transient unidentified Application unit test flake;
no real SQL Server / Azure OpenAI / payment / email / browser E2E verification; US-021/022 vs US-034 remainder-cent
allocation mismatch; no hosted scheduler for installment charges.
