> **Superseded for visuals (rev. 3).** The clickable HTML prototype in [prototype/index.html](prototype/index.html) is the visual and flow source of truth (ADR-019). This document is kept as a written spec; where they differ, the prototype and screens.json win.

# Page design 06 — AI assistant

Stories: US-021, US-022. UC-015, UC-016.

## P-18 Assistant panel
```
+ SPARK Assistant ------------------ [-][x] +
| AI assistant. Never share card details here.|
| You: I want a cozy Christmas porch, 2 rooms|
|      inside too, budget around 1,500        |
| Bot: Here are 3 options... [card][card]     |
|      Signature, 2 rooms + porch: $1,380     |
|      Discounts: first-time -10% (-$138)     |
|      [Add to cart] [Show details]           |
| Cart updated: added "Christmas 2026 - Lake house" [View cart]|
| [type a message..........................][Send]|
| Need a person? [Talk to staff]              |
+---------------------------------------------+
```
Behaviour: assistant proposes; cart changes happen only on explicit customer instruction or button (shows "Added to cart" with diff and Undo). "Ready to buy?" -> shows final cart review card and `[Go to secure checkout]` link (never "place order" in chat). Card number in message -> message masked, notice "Please don't share card details here. Use secure checkout." Handoff card: "I've passed this to our team (reference H-123). We'll reply by email within <SLA>." with conversation summary preview.
States: typing indicator (live region), assistant unavailable (fallback links to catalog and staff contact), error with retry, rate-limited.
Responsive: desktop docked side panel 380 px; tablet overlay; mobile full-screen sheet with back button. A11y: dialog with focus management, messages in `role=log` with `aria-live=polite`, cards keyboard operable, Escape closes, send via Enter / button, assistant messages labelled "Assistant said".
