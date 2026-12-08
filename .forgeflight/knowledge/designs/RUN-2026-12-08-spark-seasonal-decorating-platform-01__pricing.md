# Contract: pricing, discounts, loyalty (v1)

Owner stories: US-011, US-012, US-013. This is the single pricing authority used by storefront, cart, checkout and the assistant (ADR-002).

## Pricing quote
`POST /pricing/quote` request `{ lines:[planLine...], giftLines?:[...], redeemPoints?:int, asOf? }` -> 200
```json
{ "quoteId": "q_...", "currency": "USD", "configVersion": "pv_2026_12_01",
  "lines": [{ "lineId": "", "base": {"amount":0}, "addOns": [], "unconfirmed": [{"label":"specialty","reason":"custom quote"}], "subtotal": {} }],
  "discounts": [{ "ruleId": "", "name": "", "savings": {"amount":0}, "appliedTo": ["lineId"] }],
  "points": { "redeemed": 0, "redeemValue": {}, "toEarn": 0 },
  "taxes": [{ "name": "", "amount": {} }], "fees": [{ "name": "", "amount": {} }],
  "totalDue": {}, "totalToBeQuoted": true, "paymentSchedule": [{ "dueOn": "", "amount": {} }], "renewalTerms": {} }
```
Pure function of (input, configVersion, asOf): identical result for storefront and assistant. Quote expires (default 15 min, config).

## Tiers and rules (read)
`GET /tiers` (inclusions per tier), `GET /addons`, `GET /offers` (eligible for the signed-in customer).

## Discount rule (data)
`{ id, name, type: FIRST_TIME|MULTI_SEASON|MULTI_YEAR|MULTI_HOME|PROMO, value: {percent|amountOff}, eligibility:{minSeasons?,minYears?,minHomes?,firstOrderOnly?}, validFrom, validTo, stackingGroup, priority, stackable:boolean, maxDiscountPct? }`. Evaluation: filter eligible and unexpired, sort by priority, apply non-stackable rule exclusivity per `stackingGroup`, enforce `maxDiscountPct` cap (open decision O-3).

## Loyalty
| Method | Path | Notes |
|---|---|---|
| GET | `/me/loyalty` | `{ balance, activity:[{ts,type:EARN|REDEEM|REVERSAL|ADJUST,points,orderId}] }` |
| GET | `/me/loyalty/rewards` | eligible rewards |
Ledger rules: EARN on order `COMPLETED` for eligible lines at `earnRate`; REDEEM at finalization; REVERSAL on refund proportional to refunded amount; balance never below zero.

## Data (logical)
`price_book(version,effectiveFrom)`, `tier`, `price_rule`, `discount_rule`, `loyalty_rule`, `loyalty_ledger(id,customerId,type,points,orderId,ruleVersion,ts)`.

## Compatibility
New config version = new rows; old versions immutable (ADR-006).
