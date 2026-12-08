# Page design 07 — Admin: catalog, seasons, pricing, rules

Stories: US-023, US-024. UC-017, UC-018. Staff realm only; separate sign-in and visual distinction ("SPARK Admin" banner).

## A-01 Admin shell
Left nav (desktop) / drawer (mobile): Dashboard, Seasons, Designs, Categories, Packages & Tiers, Add-ons, Service areas, Pricing, Discounts, Loyalty, Gift terms, Audit. Items hidden or disabled with tooltip text per role.

## A-02 Seasons and booking windows
Table per year: season, booking opens, booking closes, service from/to, status (Open/Scheduled/Closed). `[Edit]` dialog with date validation (open < close < service). Preview "customers see: Opens Jan 15".

## A-03 Designs
List with status (Draft/Published/Retired), season, spaces, last updated, filters. Editor: title, season, spaces, styles, inclusions, applicable tiers, add-ons, restrictions, **images with required alt text field per image**, order. `[Preview as customer]`, `[Publish]` (disabled with reason "Alt text missing on 2 images"), `[Retire]` (confirm; note existing orders unaffected).

## A-04 Categories, packages, tiers, add-ons, service areas
Simple CRUD tables with inline validation. Tier editor: name, inclusions list, price modifiers. Service area editor: postal codes list/upload, restrictions text, capacity defaults.

## A-05 Pricing, discounts, loyalty, gift terms
Versioned editors: every save asks for `Effective from` date and shows a **diff** against the current version and the message "Confirmed orders are not affected." Discount rule form: type, value, eligibility, validity, stacking group, priority, stackable, cap. Rule tester: enter sample cart -> shows applied discounts and savings (uses real engine). Loyalty: earn rate, redemption rate, reward list, expiry. Gift terms: expiry, transferability, refund text. Requires admin role; operations sees read-only.

## A-06 Audit log
Filter by entity/actor/date; rows with before/after diff; read-only; export CSV.

States/accessibility: same as design system; tables sortable with `aria-sort`, dialogs trap focus, confirm dialogs for destructive actions.
