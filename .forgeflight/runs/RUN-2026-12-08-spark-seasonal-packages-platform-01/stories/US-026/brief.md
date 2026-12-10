# Story brief US-026: Assistant guardrails, Azure OpenAI adapter and staff handoff

Run: RUN-2026-12-08-spark-seasonal-packages-platform-01 | child instance: sb-us026 | branch/worktree: forgeflight/RUN-2026-12-08-spark-seasonal-packages-platform-01/US-026
Epic: EP-006 | Use cases: UC-015, UC-016 | Depends on (integrated): US-025, US-022

## Acceptance criteria
- AC-083: Given a cart prepared with the assistant, When the customer asks to buy, Then the assistant shows the final cart and links to secure checkout and never places the order itself.
- AC-084: Given a message containing card details, When the assistant receives it, Then it asks the customer not to share them, redacts them from stored history, and never requests card data.
- AC-085: Given a custom quote, a payment issue or an unresolved request, When the assistant cannot complete it, Then it hands off to staff (queue of the customer's location) with a conversation summary and informs the customer.
- AC-086: Given the assistant model call, When it is made, Then it goes through the `IChatModel` adapter to Azure OpenAI configuration, carries no card data or unnecessary PII (no email/phone/address), and tests substitute a recorded fake. (Q14)

## Screens (the HTML prototype is the visual and behavioural source of truth)
Prototype: docs/designs/prototype/ (flow index: docs/designs/prototype/index.html; design tokens: docs/designs/prototype/tokens.css; design system: docs/designs/prototype/design-system.html; read-only, never edit it from a story)
- SCR-033 Assistant: package suggestion and cart edit [Customer] docs/designs/prototype/assistcart.html | states: default, error | next: SCR-019 | ACs AC-083, AC-084, AC-085, AC-086
- SCR-034 Hand off to staff [Customer] docs/designs/prototype/handoff.html | states: default, queued | next: SCR-004 | ACs AC-083, AC-084, AC-085, AC-086
- SCR-045 Assistant hand-off queue [Location staff / Central Admin] docs/designs/prototype/handoffq.html | states: default, empty | next: SCR-046 | ACs AC-083, AC-084, AC-085, AC-086
Implement each screen from its HTML: same structure/semantics, tokens, copy, responsive behaviour and every listed state (default, empty, loading, error...). Fidelity to the prototype is reviewed by Lens (screens fidelity). If the design must change, stop and report it; do not diverge silently.

## Boundaries
- Files you own: src/api/Spark.Domain/Assistant/AssistantGuard.cs, src/api/Spark.Application/Assistant/AssistantGuardService.cs, src/api/Spark.Infrastructure/Assistant/AssistantGuardConfiguration.cs, src/api/Spark.Infrastructure/Assistant/AssistantGuardRepository.cs, src/api/Spark.Api/Assistant/AssistantGuardEndpoints.cs, tests/api/Spark.Application.Tests/Assistant/AssistantGuardServiceTests.cs, tests/api/Spark.Api.Tests/Assistant/AssistantGuardApiTests.cs, src/web/src/pages/AssistantCart.tsx, src/web/src/pages/AssistantCart.test.tsx, src/web/src/pages/Handoff.tsx, src/web/src/pages/Handoff.test.tsx, src/web/src/admin/HandoffQueue.tsx, src/web/src/admin/HandoffQueue.test.tsx, src/api/Spark.Application/Assistant/IChatModel.cs
- Contracts: docs/blueprint/contracts/assistant.md
- Page designs: -
- Do not edit files owned by other stories; if a change is required, stop and report it (it needs an agreed contract change).

## Protocol (internal bounded loop)
1. `story step --run RUN-2026-12-08-spark-seasonal-packages-platform-01 --story US-026 --step code|test|build|review --result passed|failed --evidence "<cmd + exit code>"` in order; link impl: `link --ac <AC> --impl <path>`; record each AC: `test --ac <AC> ...`.
2. Any failure restarts the loop from code; max 3 failed cycles, then the story and run block for a human.
3. When all four steps passed, the orchestrator runs the accumulated regression suite and `story integrate`.

Context to load: this brief, `kb context --query "Assistant guardrails, Azure OpenAI adapter and staff handoff" --limit 5`, the files above. Tier: standard (see model-policy.json storyPipeline).
