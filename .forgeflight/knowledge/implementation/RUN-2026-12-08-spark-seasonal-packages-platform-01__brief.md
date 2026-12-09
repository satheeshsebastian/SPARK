# Story brief US-027: Admin pricing, discount cap, tier points rates, gift terms and audit trail

Run: RUN-2026-12-08-spark-seasonal-packages-platform-01 | child instance: sb-us027 | branch/worktree: forgeflight/RUN-2026-12-08-spark-seasonal-packages-platform-01/US-027
Epic: EP-007 | Use cases: UC-018 | Depends on (integrated): US-009, US-016

## Acceptance criteria
- AC-087: Given a Central Admin sets add-on and fee prices, discount eligibility, the discount cap, gift terms and tier points rates, When they save, Then the new version takes effect at its effective date. (Q11, Q12)
- AC-088: Given a confirmed order, When catalog, package or pricing changes are published later, Then the confirmed order's price and terms are unchanged.
- AC-089: Given a change to pricing, a package, a promotion or a refund, When it is saved, Then an audit entry records the actor, time and before and after values.

## Screens (the HTML prototype is the visual and behavioural source of truth)
Prototype: docs/designs/prototype/ (flow index: docs/designs/prototype/index.html; design tokens: docs/designs/prototype/tokens.css; design system: docs/designs/prototype/design-system.html; read-only, never edit it from a story)
- SCR-057 Prices and gift terms [Central Admin] docs/designs/prototype/pricingadmin.html | states: default, forbidden | next: SCR-058 | ACs AC-087, AC-088, AC-089
- SCR-058 Discounts and cap [Central Admin] docs/designs/prototype/discountsadmin.html | states: default, error | next: SCR-059 | ACs AC-087, AC-088, AC-089
- SCR-059 Loyalty rules [Central Admin] docs/designs/prototype/loyaltyadmin.html | states: default, error | next: SCR-060 | ACs AC-087, AC-088, AC-089
- SCR-060 Audit log [Central Admin] docs/designs/prototype/audit.html | states: default, empty, forbidden, loading | next: - | ACs AC-087, AC-088, AC-089
Implement each screen from its HTML: same structure/semantics, tokens, copy, responsive behaviour and every listed state (default, empty, loading, error...). Fidelity to the prototype is reviewed by Lens (screens fidelity). If the design must change, stop and report it; do not diverge silently.

## Boundaries
- Files you own: src/api/Spark.Domain/AdminPricing/PricingConfig.cs, src/api/Spark.Application/AdminPricing/PricingConfigService.cs, src/api/Spark.Infrastructure/AdminPricing/PricingConfigConfiguration.cs, src/api/Spark.Infrastructure/AdminPricing/PricingConfigRepository.cs, src/api/Spark.Api/AdminPricing/PricingConfigEndpoints.cs, tests/api/Spark.Application.Tests/AdminPricing/PricingConfigServiceTests.cs, tests/api/Spark.Api.Tests/AdminPricing/PricingConfigApiTests.cs, src/web/src/admin/PricingAdmin.tsx, src/web/src/admin/PricingAdmin.test.tsx, src/web/src/admin/DiscountsAdmin.tsx, src/web/src/admin/DiscountsAdmin.test.tsx, src/web/src/admin/LoyaltyAdmin.tsx, src/web/src/admin/LoyaltyAdmin.test.tsx, src/web/src/admin/AuditLog.tsx, src/web/src/admin/AuditLog.test.tsx, src/api/Spark.Domain/Audit/AuditEntry.cs
- Contracts: docs/blueprint/contracts/admin.md, docs/blueprint/contracts/pricing.md
- Page designs: -
- Do not edit files owned by other stories; if a change is required, stop and report it (it needs an agreed contract change).

## Protocol (internal bounded loop)
1. `story step --run RUN-2026-12-08-spark-seasonal-packages-platform-01 --story US-027 --step code|test|build|review --result passed|failed --evidence "<cmd + exit code>"` in order; link impl: `link --ac <AC> --impl <path>`; record each AC: `test --ac <AC> ...`.
2. Any failure restarts the loop from code; max 3 failed cycles, then the story and run block for a human.
3. When all four steps passed, the orchestrator runs the accumulated regression suite and `story integrate`.

Context to load: this brief, `kb context --query "Admin pricing, discount cap, tier points rates, gift terms and audit trail" --limit 5`, the files above. Tier: standard (see model-policy.json storyPipeline).
