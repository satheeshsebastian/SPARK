# Story brief US-030: Mobile-first responsive and accessible UI foundation

Run: RUN-2026-12-08-spark-seasonal-packages-platform-01 | child instance: sb-us030 | branch/worktree: main
Epic: EP-008 | Use cases: UC-022 | Depends on (integrated): US-001

## Acceptance criteria
- AC-098: Given viewport widths of 360, 768 and 1280 pixels, When key pages render, Then content is usable with no horizontal scrolling and the 360 layout is designed first (mobile-first). (Q17)
- AC-099: Given any form, When used by keyboard only, Then every field and action is reachable with visible focus, fields have labels and errors are announced to assistive technology.
- AC-100: Given any informational image, When rendered, Then it has meaningful alt text and decorative images are hidden from assistive technology.
- AC-101: Given the collections Fall, Spring, Christmas and Summer, When a package or collection page renders, Then the seasonal accent colors apply from shared design tokens while text and controls keep at least 4.5:1 contrast. (Q16)

## Screens (the HTML prototype is the visual and behavioural source of truth)
Prototype: docs/designs/prototype/ (flow index: docs/designs/prototype/index.html; design tokens: docs/designs/prototype/tokens.css; design system: docs/designs/prototype/design-system.html; read-only, never edit it from a story)
- SCR-036 Errors and offline [Customer] docs/designs/prototype/errors.html | states: notfound, forbidden, servererror, offline | next: SCR-062 | ACs AC-098, AC-099, AC-100, AC-101
- SCR-062 Design system [Customer] docs/designs/prototype/design-system.html | states: default, states | next: - | ACs AC-098, AC-099, AC-100, AC-101
Implement each screen from its HTML: same structure/semantics, tokens, copy, responsive behaviour and every listed state (default, empty, loading, error...). Fidelity to the prototype is reviewed by Lens (screens fidelity). If the design must change, stop and report it; do not diverge silently.

## Boundaries
- Files you own: src/web/src/styles/tokens.css, src/web/src/styles/app.css, src/web/src/styles/seasons.css, src/web/src/pages/Errors.tsx, src/web/src/pages/Errors.test.tsx, src/web/src/pages/DesignSystem.tsx, src/web/src/pages/DesignSystem.test.tsx, src/web/src/components/SiteHeader.tsx, src/web/src/components/SiteHeader.test.tsx, src/web/src/components/Field.tsx, src/web/src/components/Field.test.tsx, tests/web/a11y/axe.spec.ts
- Contracts: docs/blueprint/contracts/platform.md
- Page designs: -
- Do not edit files owned by other stories; if a change is required, stop and report it (it needs an agreed contract change).

## Protocol (internal bounded loop)
1. `story step --run RUN-2026-12-08-spark-seasonal-packages-platform-01 --story US-030 --step code|test|build|review --result passed|failed --evidence "<cmd + exit code>"` in order; link impl: `link --ac <AC> --impl <path>`; record each AC: `test --ac <AC> ...`.
2. Any failure restarts the loop from code; max 3 failed cycles, then the story and run block for a human.
3. When all four steps passed, the orchestrator runs the accumulated regression suite and `story integrate`.

Context to load: this brief, `kb context --query "Mobile-first responsive and accessible UI foundation" --limit 5`, the files above. Tier: standard (see model-policy.json storyPipeline).
