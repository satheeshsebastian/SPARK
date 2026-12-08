> **Superseded for visuals (rev. 3).** The clickable HTML prototype in [prototype/index.html](prototype/index.html) is the visual and flow source of truth (ADR-019). This document is kept as a written spec; where they differ, the prototype and screens.json win.

# Page design 03 — Plan builder, scope, tier, specialty requests

Stories: US-008, US-009, US-010, US-011. UC-005, UC-007, UC-008.

## P-10 Plan builder (stepper)
```
Step 1 Home & seasons -> 2 Scope -> 3 Designs -> 4 Tier & add-ons -> 5 Review     | Live price panel |
```
**Step 1**: choose home (shows serviceable badge); season/year matrix:
```
            2026   2027   2028
Fall        [x]    [ ]    [ ]
Spring      closed (opens Jan 15)
Christmas   [x]    [ ]    [ ]
Summer      [ ]    [ ]    [ ]
```
Closed windows are disabled with text "Opens <date>". Each ticked cell becomes a plan line.
**Step 2 Scope** per line: radio group Interior only / Exterior only / Both. Interior: room type steppers (Living room [-] 2 [+], Kitchen, Bedroom, ...). Exterior: checkboxes Entryway, Porch, Yard, ... Interior and exterior configured independently.
**Step 3 Designs**: for each selected space a design slot with `[Choose design]` opening a filtered gallery (eligible only); `Mix and match` allowed; ineligible shows reason.
**Step 4 Tier & add-ons**: three tier cards comparing inclusions side by side (table on desktop, accordion on mobile); add-on checkboxes with prices; **Specialty request** textarea "Anything special? (custom quote may apply)" -> shows badge `Custom quote required` and note "Cost not yet confirmed".
**Step 5 Review**: lines summary, edit links, `[Add to cart]`.

## Live price panel
Sticky right panel (desktop) / bottom bar with expandable sheet (mobile): lines, add-ons, discounts (name + savings), "To be quoted: Specialty request (not included in total)", estimated total. Updates on each change; announced politely ("Total updated to $1,240"). Loading state shows previous total greyed with spinner (never blank).

## States
Loading (quote pending), error (quote failed: retry, last good price retained), disabled steps until required inputs complete, success toast on Add to cart. Responsive: stepper collapses to "Step 2 of 5" on mobile. A11y: stepper is an ordered list with `aria-current="step"`; steppers (+/-) are buttons with names; validation errors summarized.
