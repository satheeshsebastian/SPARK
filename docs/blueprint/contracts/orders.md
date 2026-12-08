# Contract: orders, snapshot, change requests (v2)
Owner stories: US-022 (snapshot creation), US-024, US-033.

| Method | Path | Notes |
|---|---|---|
| GET | `/me/orders`, `/me/orders/{id}` | detail includes the immutable `snapshot` |
| POST | `/me/orders/{id}/change-requests` | `{type: CHANGE|CANCEL, reason, requestedDate?}`; order unchanged until approved |
| GET | `/staff/change-requests` | scoped to the staff member's locations |
| POST | `/staff/change-requests/{id}/decide` | `{decision: APPROVE|DENY, reason}`; never refunds |
| POST | `/staff/orders/{id}/refund` | admin-only (Location Admin own location, Central Admin all); 403 for crew managers; 422 `GIFT_NON_REFUNDABLE` for sent gifts |

## Order snapshot (immutable, versioned)
```json
{ "snapshotVersion": 7, "configVersion": "pv_2026_12_01", "currency": "USD",
  "lines": [{ "packageId": "", "packageName": "Fall Cozy Home", "packageVersion": 7, "collection": "FALL", "tier": "SIGNATURE", "scope": "BOTH",
    "interior": { "defaultRooms": 3, "rooms": 4, "roomTypes": ["Living room","Dining room","Bedroom","Kitchen"], "base": {}, "extraRooms": 1, "extraRoomPrice": {}, "items": [{ "scope": "Living room", "item": "Mantel garland", "sku": "", "qty": 1 }] },
    "exterior": { "areas": ["Entryway","Porch"], "base": {}, "items": [] },
    "addOns": [{ "item": "Extra wreath", "qty": 1, "price": {} }], "discounts": [], "tax": {}, "total": {} }] }
```
Rules: written once at webhook confirmation inside the order transaction; no update path exists (no UPDATE permission on the snapshot column; admin/catalog endpoints cannot modify it); reports and order detail read the snapshot, not the live catalog (AC-073, AC-074, AC-078, AC-097).
