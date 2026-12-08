> **Superseded for visuals (rev. 3).** The clickable HTML prototype in [prototype/index.html](prototype/index.html) is the visual and flow source of truth (ADR-019). This document is kept as a written spec; where they differ, the prototype and screens.json win.

# Page design 00 — Design system, layout, responsive and accessibility rules

Applies to every page. Stories: US-027 (owner), all UI stories consume.

## App shell (all breakpoints)
```
Mobile 360            Tablet 768                      Desktop 1280
+----------------+    +---------------------------+   +--------------------------------------------+
| [=] SPARK  [Cart]|  | SPARK  Seasons Browse Plan|   | SPARK  Seasons  Browse  My Plan  Gifts  Cart |
+----------------+    | [Chat] [Cart(2)] [Account]|   |                  [Chat] [Cart(2)] [Account]  |
| main content   |    +---------------------------+   +--------------------------------------------+
| (single column)|    | main (2 columns)          |   | main (up to 12 cols, max-width 1200)         |
+----------------+    +---------------------------+   +--------------------------------------------+
| [Chat bubble]  |    | footer                    |   | footer                                       |
+----------------+
```
- Skip link "Skip to main content" first in tab order; landmarks: header, nav, main, footer; one h1 per page.
- Breakpoints: 360 (single column, bottom-sheet filters, hamburger nav), 768 (2 columns, side drawer filters), 1280 (3-4 column gallery, sticky order summary). No horizontal scroll at 320-1920 px; touch targets >= 44x44 px.
- Chat assistant: floating button bottom right (mobile: full-screen sheet).

## Tokens and components
Colour contrast >= 4.5:1 text, 3:1 UI; focus ring 3 px high-contrast, never removed; seasonal themes (Fall/Spring/Christmas/Summer) only change accent imagery, never contrast ratios. Respect `prefers-reduced-motion`. Text scalable to 200% without loss.

## Standard states (every data view)
| State | Behaviour |
|---|---|
| Loading | skeleton + `aria-busy`, status announced politely |
| Empty | explanation + primary action (e.g. "No designs match; clear filters") |
| Error | inline summary, `role=alert`, retry action, request id shown for support |
| Success | confirmation toast in a live region (`role=status`), persists >= 5 s, dismissible |
| Disabled | `aria-disabled` with reason text, not colour alone |

## Forms
Visible label per field, helper text via `aria-describedby`, required marked in text, errors inline plus summary at top receiving focus on submit, `autocomplete` tokens for contact and address fields, no placeholder-only labels.

## Images
Every informational design image has meaningful alt text describing the decor (e.g. "Front porch with pumpkins, cream and orange garland and lanterns"); decorative images `alt=""`. Admin cannot publish a design with a missing alt (AC-055).

## Accessibility acceptance (maps to AC-064..066)
Keyboard-only completion of register, add to cart, checkout; screen-reader names for icon buttons; dialogs trap and restore focus; WCAG 2.2 AA axe checks in component tests.
