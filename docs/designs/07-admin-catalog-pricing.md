> **Superseded for visuals (rev. 3).** The clickable HTML prototype in [prototype/index.html](prototype/index.html) is the visual and flow source of truth (ADR-019). This document is kept as a written spec; where they differ, the prototype and screens.json win.

# Page design 07 — Admin: catalog, seasons, pricing, rules

Stories: US-023, US-024. UC-017, UC-018. Staff realm only; separate sign-in and visual distinction ("SPARK Admin" banner).

## A-01 Admin shell
Left nav (desktop) / drawer (mobile): Dashboard, Locations (Central Admin), Seasons, Designs, Categories, Packages & Tiers, Add-ons, Service areas, Pricing, Discounts (+cap), Loyalty (tier rates), Gift terms, Staff, Audit. A **location switcher** in the header shows the caller's locations (single location is fixed; Central Admin has "All locations"). Items hidden or disabled with tooltip text per role (Location Crew Manager / Location Admin / Central Admin); server enforces regardless.

## A-02 Seasons and booking windows
Table per year: season, booking opens, booking closes, service from/to, status (Open/Scheduled/Closed). `[Edit]` dialog with date validation (open < close < service). Preview "customers see: Opens Jan 15".

## A-03 Designs
List with status (Draft/Published/Retired), season, spaces, last updated, filters. Editor: title, season, spaces, styles, inclusions, applicable tiers, add-ons, restrictions, **images with required alt text field per image**, order. `[Preview as customer]`, `[Publish]` (disabled with reason "Alt text missing on 2 images"), `[Retire]` (confirm; note existing orders unaffected).

## A-04 Categories, packages, tiers, add-ons, service areas
Simple CRUD tables with inline validation. Tier editor: name, inclusions list, price modifiers. Service area editor: postal codes list/upload (Location Admin: within own location; overlap with another location rejected with the owning location named), restrictions text, capacity defaults. Locations are managed in page 09.

## A-05 Pricing, discounts, loyalty, gift terms
Versioned editors: every save asks for `Effective from` date and shows a **diff** against the current version and the message "Confirmed orders are not affected." Discount rule form: type, value, eligibility, validity, priority. A separate **Discount cap** card (max % of eligible subtotal) explains: "All eligible discounts stack until the cap; reduction follows priority order." Rule tester: enter sample cart -> shows applied discounts, savings and whether the cap applied (uses real engine). Loyalty: **earn rate per tier** (Essential/Signature/Premium; warns if a higher tier earns less), redemption rate, reward list, expiry. Gift terms: expiry, transferability, "non-refundable once sent" text. Central Admin edits; Location roles see read-only (prices are global).

## A-06 Audit log
Filter by entity/actor/date; rows with before/after diff; read-only; export CSV.

States/accessibility: same as design system; tables sortable with `aria-sort`, dialogs trap focus, confirm dialogs for destructive actions.
