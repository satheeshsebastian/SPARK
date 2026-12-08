# Contract: cart, gifts, checkout, payments, installments (v2)
Owner stories: US-019, US-020, US-021, US-022, US-023, US-034.

| Method | Path | Notes |
|---|---|---|
| GET | `/me/cart?groupBy=home|recipient` | grouped lines; each line `{packageName, scope, parts, rooms, roomTypes, areas, tier, addOns, price, available}`; retired/out-of-window packages flagged `available:false` with a replacement hint |
| POST/PUT/DELETE | `/me/cart/lines[/{id}]` | add/edit/remove; validated with the pricing engine |
| POST | `/gifts` | `{cartLineSpec(package, scope, tier, rooms, addOns), recipientEmail, message<=500, sendDate, termsAccepted:true}`; terms include non-refundable and service-area restrictions |
| GET | `/gifts/{token}` | recipient view; 404/410 for invalid, expired, redeemed |
| POST | `/gifts/{token}/redeem` | `{address, date}`; address must be in a service area with capacity |
| POST | `/checkout/validate` | re-validates availability, dates, prices/config version, promotions, tax; 409 `PRICE_CHANGED` with new quote |
| POST | `/checkout/sessions` | `{payMode: FULL|INSTALLMENTS, cadence?, autoRenewOptIn=false}` -> `{hostedUrl}` (provider page); no card data ever crosses the API |
| POST | `/webhooks/payments` | signed, idempotent on provider event id; creates the order and the **package snapshot** |
| GET | `/me/installments` | schedule and status; `PUT /me/installments/{id}/auto-renew {optIn}` |

Order summary itemizes package lines, discounts, points, sales tax (tax service), fees, total in USD. Installment schedule amounts sum exactly to the total. Failed installment -> `PAST_DUE`, staff queue item, no auto-cancel.
