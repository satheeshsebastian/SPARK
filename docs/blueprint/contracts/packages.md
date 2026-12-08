# Contract: package administration (v1)
Owner stories: US-007, US-008, US-009 (and read use by US-013, US-014). Central Admin only (403 for others). Every write is audited and versioned (ADR-006).

| Method | Path | Notes |
|---|---|---|
| GET/POST/PUT | `/admin/items[/{id}]` | `{sku*, name, category, unit, active}`; 409 `SKU_EXISTS`; retire blocked by published packages: 409 `ITEM_IN_USE` |
| GET/POST/PUT | `/admin/tiers`, `/admin/room-types`, `/admin/exterior-areas` | tiers fixed to Essential/Signature/Premium (names and descriptions editable); room types and areas deactivate only when unused by published packages |
| GET/POST/PUT | `/admin/addons[/{id}]` | `{catalogItemId, price, maxQuantity, packageIds[]}` |
| GET/POST/PUT | `/admin/packages[/{id}]` | `{name, collection, defaultRooms N, maxRooms, seasonWindowId, description, image+altText}` |
| PUT | `/admin/packages/{id}/parts/{kind}` | kind INTERIOR or EXTERIOR; body: `scopes:[{roomTypeId|areaId, optional, optionalPrice, items:[{catalogItemId, perTier:[{tierId, quantity, qualityNote}]}]}]` |
| PUT | `/admin/packages/{id}/prices` | `[{part, tierId, basePrice, extraRoomPrice?}]` (extra-room price only for INTERIOR) |
| POST | `/admin/packages/{id}/publish` | validates: both parts exist; each part has items for every tier; every (part, tier) priced; N >= 1 and N <= MaxRooms; image alt text; else 422 `PACKAGE_INCOMPLETE` with the missing list |
| POST | `/admin/packages/{id}/retire` | hides from new selections; confirmed orders unchanged |

Editing a published package creates a new version; carts show the new price, confirmed orders keep their snapshot (see [orders.md](orders.md)).
