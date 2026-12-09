# Story brief US-025: Assistant chat: package recommendations, pricing and cart actions

Run: RUN-2026-12-08-spark-seasonal-packages-platform-01 | child instance: sb-us025 | branch/worktree: forgeflight/RUN-2026-12-08-spark-seasonal-packages-platform-01/US-025
Epic: EP-006 | Use cases: UC-015 | Depends on (integrated): US-019, US-016

## Acceptance criteria
- AC-080: Given a customer describes wants in everyday language, When they message the assistant, Then it recommends published packages from the live catalog, explains what each part includes, and explains prices and eligible offers.
- AC-081: Given the customer directs a change, When the assistant adds or edits a package selection (part, room count, tier, add-ons), Then the cart changes only after that instruction and the change is visible in the cart. (Q18..Q21)
- AC-082: Given a package selection built or edited through the assistant, When it is priced, Then the assistant applies the same package, room and add-on rules and the same prices as the configurator, never inventing items or prices.

## Screens (the HTML prototype is the visual and behavioural source of truth)
Prototype: docs/designs/prototype/ (flow index: docs/designs/prototype/index.html; design tokens: docs/designs/prototype/tokens.css; design system: docs/designs/prototype/design-system.html; read-only, never edit it from a story)
- SCR-032 Chat assistant [Customer] docs/designs/prototype/assistant.html | states: default, loading, error | next: SCR-033, SCR-034 | ACs AC-080, AC-081, AC-082
Implement each screen from its HTML: same structure/semantics, tokens, copy, responsive behaviour and every listed state (default, empty, loading, error...). Fidelity to the prototype is reviewed by Lens (screens fidelity). If the design must change, stop and report it; do not diverge silently.

## Boundaries
- Files you own: src/api/Spark.Domain/Assistant/AssistantChat.cs, src/api/Spark.Application/Assistant/AssistantChatService.cs, src/api/Spark.Infrastructure/Assistant/AssistantChatConfiguration.cs, src/api/Spark.Infrastructure/Assistant/AssistantChatRepository.cs, src/api/Spark.Api/Assistant/AssistantChatEndpoints.cs, tests/api/Spark.Application.Tests/Assistant/AssistantChatServiceTests.cs, tests/api/Spark.Api.Tests/Assistant/AssistantChatApiTests.cs, src/web/src/components/AssistantPanel.tsx, src/web/src/components/AssistantPanel.test.tsx, src/web/src/pages/Assistant.tsx, src/web/src/pages/Assistant.test.tsx
- Contracts: docs/blueprint/contracts/assistant.md, docs/blueprint/contracts/pricing.md
- Page designs: -
- Do not edit files owned by other stories; if a change is required, stop and report it (it needs an agreed contract change).

## Protocol (internal bounded loop)
1. `story step --run RUN-2026-12-08-spark-seasonal-packages-platform-01 --story US-025 --step code|test|build|review --result passed|failed --evidence "<cmd + exit code>"` in order; link impl: `link --ac <AC> --impl <path>`; record each AC: `test --ac <AC> ...`.
2. Any failure restarts the loop from code; max 3 failed cycles, then the story and run block for a human.
3. When all four steps passed, the orchestrator runs the accumulated regression suite and `story integrate`.

Context to load: this brief, `kb context --query "Assistant chat: package recommendations, pricing and cart actions" --limit 5`, the files above. Tier: standard (see model-policy.json storyPipeline).
