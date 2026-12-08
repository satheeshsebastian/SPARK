# Contract: pricing, discounts, loyalty (v1)

Owner stories: US-011, US-012, US-013. This is the single pricing authority used by storefront, cart, checkout and the assistant (ADR-002).

## Pricing quote
`POST /pricing/quote` request `{ lines:[planLine...], giftLines?:[...], redeemPoints?:int, asOf? }` -> 200
```json
{ "quoteId": "q_...", "currency": "USD", "configVersion": "pv_2026_12_01",
  "lines": [{ "lineId": "", "base": {"amount":0}, "addOns": [], "unconfirmed": [{"label":"specialty","reason":"custom quote"}], "subtotal": {} }],
  "discounts": [{ "ruleId": "", "name": "", "savings": {"amount":0}, "appliedTo": ["lineId"] }], "capApplied": false,
  "points": { "redeemed": 0, "redeemValue": {}, "toEarn": 0, "toEarnByLine": [{"lineId":"","tier":"","points":0}] },
  "taxes": [{ "name": "", "jurisdiction": "", "amount": {} }], "fees": [{ "name": "", "amount": {} }], "taxSource": "TAX_SERVICE",
  "totalDue": {}, "totalToBeQuoted": true,
  "paymentOptions": [
    { "mode": "FULL", "dueNow": {}, "schedule": [{ "dueOn": "", "amount": {} }] },
    { "mode": "INSTALLMENTS", "cadence": "PER_SEASON|PER_YEAR", "dueNow": {}, "schedule": [{ "dueOn": "", "amount": {} }] } ],
  "renewalTerms": { "autoRenewOptIn": false, "text": "", "termsVersion": "" } }
```
Pure function of (input, configVersion, asOf, tax result): identical result for storefront and assistant. Sales tax comes from the `ITaxService` port at quote time (ASSUMPTION-007: tax-service outage -> 503 `TAX_UNAVAILABLE`, no estimate). Quote expires (default 15 min, config).

## Tiers and rules (read)
`GET /tiers` (inclusions per tier), `GET /addons`, `GET /offers` (eligible for the signed-in customer).

## Discount rule (data) — rev. 2 (BMAD-Q12)
`{ id, name, type: FIRST_TIME|MULTI_SEASON|MULTI_YEAR|MULTI_HOME|PROMO, value: {percent|amountOff}, eligibility:{minSeasons?,minYears?,minHomes?,firstOrderOnly?}, validFrom, validTo, priority }`.
Global cap config: `discount_cap { maxDiscountPct, effectiveFrom }` (placeholder 30, O-3).
Evaluation: (1) filter eligible and unexpired rules; (2) **all stack**; (3) sort ascending `priority` (ties by id); (4) compute each rule's savings against the eligible subtotal; (5) accumulate in order until the cumulative savings reach `maxDiscountPct` of the eligible subtotal, truncating the last applied rule's savings to the remainder; later rules show 0 savings; (6) response flag `capApplied: true` when truncation or zeroing happened. Percent rules are computed on the eligible subtotal before tax, amounts in minor units, remainder rounding to the first line. `stackingGroup`, `stackable` and per-rule `maxDiscountPct` from rev. 1 are removed (not yet implemented, so no compatibility impact).

## Loyalty — rev. 2 (BMAD-Q11)
`loyalty_rule { tierId -> earnRatePer100Cents (points per $1), redeemValuePerPoint, expiry?, effectiveFrom }`. Points for a completed line = floor(eligibleAmount x tier rate of the line's tier at completion date). Property: rate(Premium) >= rate(Signature) >= rate(Essential) enforced on save (422 `TIER_RATE_ORDER`) unless an admin overrides with a reason (audited).
| Method | Path | Notes |
|---|---|---|
| GET | `/me/loyalty` | `{ balance, activity:[{ts,type:EARN|REDEEM|REVERSAL|ADJUST,points,orderId,tier?}] }` |
| GET | `/me/loyalty/rewards` | eligible rewards |
Ledger rules: EARN on order line `COMPLETED` for eligible lines at the tier rate; REDEEM at finalization; REVERSAL on refund proportional to refunded amount; balance never below zero.

## Data (logical)
`price_book(version,effectiveFrom)`, `tier`, `price_rule`, `discount_rule`, `discount_cap`, `loyalty_rule(tierId, earnRate)`, `loyalty_ledger(id,customerId,type,points,orderId,tierId,ruleVersion,ts)`. Prices are global, not per location (ASSUMPTION-012, O-20).

## Compatibility
New config version = new rows; old versions immutable (ADR-006).
