# Contract: cart, gifts, checkout, payments (v1)

Owner stories: US-015, US-016, US-017, US-018, US-019, US-031.

## Cart
| Method | Path | Notes |
|---|---|---|
| GET | `/cart?groupBy=home|recipient` | lines, groups with subtotals, live quote summary (pricing contract) |
| POST | `/cart/lines` | `{ planLineId }` or `{ giftPackage:{...} }` |
| PUT/DELETE | `/cart/lines/{id}` | |
One open cart per customer; lines carry `homeId` or `recipientRef`, `season`, `year`.

## Gifts (rev. 2; BMAD-Q8)
`POST /cart/gifts` `{ package, recipientEmail, recipientName?, message(<=500), sendOn, acceptedGiftTerms:{nonRefundableOnceSent:true, termsVersion} }` (422 `GIFT_TERMS_NOT_ACCEPTED` otherwise). `GET /gifts/restrictions?postalCode=` shows area restrictions and the gift terms before purchase. After payment a single-use token (>=128-bit, hashed at rest, expiry default 365 days, config) is emailed on `sendOn`. **A gift that has been sent (`status` SENT or later) is non-refundable**: refund endpoints return 422 `GIFT_NON_REFUNDABLE`. Before `sendOn` a gift can be changed or cancelled only via a staff-reviewed change request (orders contract).
Recipient: `GET /gifts/{token}` -> `{ valid, packageSummary, message, expiresAt }`; `POST /gifts/{token}/redeem` `{ address(US), date }` -> 201 booking at the serving location | 422 `NOT_SERVICEABLE|NO_CAPACITY|TOKEN_INVALID|TOKEN_USED|TOKEN_EXPIRED|UNSUPPORTED_REGION`.

## Checkout (rev. 2; BMAD-Q4, Q5, Q10)
| Method | Path | Notes |
|---|---|---|
| POST | `/checkout/validate` | revalidates per-location availability, dates, prices, promotions and sales tax (tax service; outage -> 503 `TAX_UNAVAILABLE`, nothing held beyond the window); returns `changes[]`, fresh `quote` with `paymentOptions`; places time-boxed capacity holds on the serving location |
| POST | `/checkout/session` | requires `quoteId` still valid, `paymentMode: FULL|INSTALLMENTS` (+`cadence`), `autoRenew: boolean` (default false), `acceptedTerms:{schedule, renewal, unconfirmedCosts, giftTerms?}`; returns `{ orderDraftId, paymentUrl }` (provider hosted page: Stripe Checkout / PayPal / Adyen behind `IPaymentProvider`) |
| GET | `/checkout/session/{id}` | status `PENDING|PAID|FAILED|EXPIRED` |
| POST | `/webhooks/payments` | provider-signed; verifies signature and timestamp, idempotent on event id; on success: order `CONFIRMED`, receipt + booking summary email, redeem points; stores provider payment-method token only (never card data) when `INSTALLMENTS` or `autoRenew` |

Order is created `CONFIRMED` only from a verified webhook. Failure/expiry: holds released, no order. Card data never transits the platform (ADR-003). 

## Installments and auto-renew (US-031)
- `payment_schedule(orderId, seq, dueOn, amount, status: SCHEDULED|PAID|PAST_DUE|CANCELLED, providerRef)`: amounts including tax sum to the order total; remainder to the first installment; due dates before the related season's service start. First installment is charged at checkout; later ones by `InstallmentChargeJob` (idempotent per `(orderId, seq)`) using the stored method token.
- Failure -> `PAST_DUE`, customer email, staff queue item at the order's location; no auto-cancel (ASSUMPTION-009, O-21).
- `auto_renew_consent(orderId, optedInAt, termsVersion, revokedAt?)`. `GET/PUT /me/orders/{id}/auto-renew` `{ enabled }`; default off; revocation allowed until the notice date passes the charge; renewal notice email >= 30 days before (placeholder, ASSUMPTION-010).
- Provider capability for saved methods must be verified before build (ASSUMPTION-008).

## Data (logical)
`cart`, `cart_line`, `gift(id,tokenHash,status,sendOn,expiresAt,message,termsVersion)`, `checkout_session`, `capacity_hold(locationId,expiresAt)`, `payment_event(providerEventId unique)`, `order`, `order_line(locationId)`, `payment_schedule`, `auto_renew_consent` (see orders contract).
