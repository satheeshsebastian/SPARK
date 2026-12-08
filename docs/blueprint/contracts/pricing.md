# Contract: pricing, discounts, loyalty (v2, packages)
Owner stories: US-013 (configure), US-014 (tiers/add-ons/quote), US-015, US-016, US-017. The single pricing authority for storefront, cart, checkout and assistant (ADR-002).

## Package quote
`POST /pricing/quote` request `{ lines:[{ packageId, scope: INTERIOR|EXTERIOR|BOTH, tierId, rooms, roomTypes[], areas[], addOns:[{addOnId, qty}], recipient? }], redeemPoints?, asOf? }` -> 200
```json
{ "quoteId": "q_...", "currency": "USD", "configVersion": "pv_2026_12_01",
  "lines": [{ "lineId": "", "package": "Fall Cozy Home", "tier": "SIGNATURE",
    "parts": [ { "kind": "INTERIOR", "base": {}, "includedRooms": 3, "extraRooms": 1, "extraRoomPrice": {}, "extraRoomsTotal": {} },
               { "kind": "EXTERIOR", "base": {}, "optionalAreas": [] } ],
    "addOns": [{ "name": "", "qty": 1, "total": {} }], "unconfirmed": [{ "label": "specialty", "reason": "custom quote" }], "subtotal": {} }],
  "discounts": [{ "ruleId": "", "name": "", "savings": {}, "appliedTo": [] }], "capApplied": false,
  "points": { "redeemed": 0, "toEarn": 0 }, "taxes": [], "fees": [], "totalDue": {}, "paymentOptions": [] }
```
Formula (AC-043): `subtotal = Interior(base_tier + max(0, rooms - N) x extraRoom_tier) + Exterior(base_tier + optional areas) + add-ons`. Errors 422: `PART_REQUIRED`, `ROOMS_BELOW_DEFAULT`, `ROOMS_ABOVE_MAX`, `ADDON_NOT_ALLOWED`, `PACKAGE_NOT_AVAILABLE`; 503 `TAX_UNAVAILABLE`. The same function serves the assistant (AC-082). Quote expires after 15 minutes.

## Tiers and offers (read)
`GET /tiers` (inclusions and item quantities per tier for a package: `GET /catalog/packages/{id}/tiers`), `GET /addons?packageId=`, `GET /offers`.

## Specialty requests
`POST /me/specialty-requests` `{planLineId, description}` -> line flagged `CUSTOM_QUOTE`; cost is excluded from the payable total until staff confirm.

## Discount rule (data)
`{ id, name, type: FIRST_TIME|MULTI_SEASON|MULTI_YEAR|MULTI_HOME|PROMO, value, eligibility, validFrom, validTo, priority }`; global `discount_cap { maxDiscountPct }` (placeholder 30). All eligible rules stack in ascending priority until the cap; the response shows each rule's actual savings and `capApplied` (AC-049).

## Loyalty
`loyalty_rule { tierId -> earnRate, redeemValuePerPoint, expiry? }`; EARN at line completion using the line's tier rate, REDEEM at finalization, REVERSAL on refund; balance never below zero. `GET /me/loyalty`, `GET /me/loyalty/rewards`. Tier order enforced on save (422 `TIER_RATE_ORDER`).
