# Contract: cart, gifts, checkout, payments (v1)

Owner stories: US-015, US-016, US-017, US-018, US-019.

## Cart
| Method | Path | Notes |
|---|---|---|
| GET | `/cart?groupBy=home|recipient` | lines, groups with subtotals, live quote summary (pricing contract) |
| POST | `/cart/lines` | `{ planLineId }` or `{ giftPackage:{...} }` |
| PUT/DELETE | `/cart/lines/{id}` | |
One open cart per customer; lines carry `homeId` or `recipientRef`, `season`, `year`.

## Gifts
`POST /cart/gifts` `{ package, recipientEmail, recipientName?, message(<=500), sendOn }`. `GET /gifts/restrictions?postalCode=` shows area restrictions before purchase. After payment a single-use token (>=128-bit, hashed at rest, expiry default 365 days, config) is emailed on `sendOn`.
Recipient: `GET /gifts/{token}` -> `{ valid, packageSummary, message, expiresAt }`; `POST /gifts/{token}/redeem` `{ address, date }` -> 201 booking | 422 `NOT_SERVICEABLE|NO_CAPACITY|TOKEN_INVALID|TOKEN_USED|TOKEN_EXPIRED`.

## Checkout
| Method | Path | Notes |
|---|---|---|
| POST | `/checkout/validate` | revalidates availability, dates, prices, promotions; returns `changes[]` and fresh `quote`; places time-boxed capacity holds |
| POST | `/checkout/session` | requires `quoteId` still valid, `acceptedTerms:{multiYear, renewal, unconfirmedCosts}`; returns `{ orderDraftId, paymentUrl }` (provider hosted page) |
| GET | `/checkout/session/{id}` | status `PENDING|PAID|FAILED|EXPIRED` |
| POST | `/webhooks/payments` | provider-signed; verifies signature and timestamp, idempotent on event id; on success: order `CONFIRMED`, receipt + booking summary email, redeem points |

Order is created `CONFIRMED` only from a verified webhook. Failure/expiry: holds released, no order. Card data never transits the platform (ADR-003). Multi-year: first installment charged now; schedule stored; provider mandate for later installments; renewal explicit opt-in (ADR-012).

## Data (logical)
`cart`, `cart_line`, `gift(id,tokenHash,status,sendOn,expiresAt,message)`, `checkout_session`, `capacity_hold(expiresAt)`, `payment_event(providerEventId unique)`, `order`, `order_line` (see orders contract).
