> **Superseded for visuals (rev. 3).** The clickable HTML prototype in [prototype/index.html](prototype/index.html) is the visual and flow source of truth (ADR-019). This document is kept as a written spec; where they differ, the prototype and screens.json win.

# Page design 02 — Home, gallery, design detail, loyalty

Stories: US-007, US-013, US-029. UC-004, UC-006, UC-009.

## P-06 Personalized home
```
+ Welcome back, Dana ------------------------------+  Points: 1,240 [View]
| [Home: Lake house v]   Next open season: Christmas (books until Oct 31)  |
| Picked for you (based on: Porch, Rustic, Warm tones)      [Edit prefs]   |
| [img Fall Porch][img Cozy Living][img Entryway Wreath]  ... [Browse all] |
| Offers for you:  [ First-time 10% ] [ Multi-season bundle ] (with expiry)|
| Seasons:  [Fall][Spring][Christmas][Summer]  (closed = shows opens date) |
+--------------------------------------------------------------------------+
```
States: no preferences -> prompt "Tell us your style" + popular designs; no offers -> section hidden; loading skeletons. `Browse the full catalog` always visible (AC-033). Mobile: horizontal carousels become vertical lists (no carousel-only access); desktop: 4-col grid.

## P-07 Gallery
```
Filters: Season [v] Room type [v] Exterior area [v] Style [v]   [Clear]   42 designs
+--------+ +--------+ +--------+ +--------+
| image  | | image  | | image  | | image  |
| title  | | title  | | title  | | title  |
| tiers  | | tiers  | | tiers  | | tiers  |
+--------+ +--------+ +--------+ +--------+
```
Filters mobile = "Filters" button opening bottom sheet with Apply; desktop = left rail. Active filters shown as removable chips; result count in live region. Empty: "No designs match. [Clear filters]". Pagination (not infinite scroll).

## P-08 Design detail
Image gallery (thumbnails keyboard navigable, each with alt), title, season, spaces it fits, **Inclusions** list, **Service tiers** (Essential/Signature/Premium availability), **Add-ons** with prices, **Restrictions** (e.g. "Not available for yards over 5,000 sq ft"). Actions: `[Add to plan]` (choose home, season/year, space) ; ineligible combinations disabled with reason text (AC-015). A11y: image gallery is a labelled region with prev/next buttons and "image 2 of 6".

## P-09 Loyalty
Balance card; "How you earn / redeem" text from configuration **showing points per $1 for each service tier** (e.g. "Essential 1.0, Signature 1.5, Premium 2.0 points per $1 — sample values"); activity table (date, type EARN/REDEEM/REVERSAL, points, tier, order link); eligible rewards with `[Redeem]` (applies in cart). Empty: "No activity yet". Table has proper headers and a mobile stacked layout.
