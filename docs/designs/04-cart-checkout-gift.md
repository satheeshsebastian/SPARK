> **Superseded for visuals (rev. 3).** The clickable HTML prototype in [prototype/index.html](prototype/index.html) is the visual and flow source of truth (ADR-019). This document is kept as a written spec; where they differ, the prototype and screens.json win.

# Page design 04 — Cart, gift purchase, checkout, payment return

Stories: US-012 (discount display), US-015, US-016, US-017, US-018, US-031. UC-010, UC-011, UC-013, UC-028.

## P-11 Cart
```
Cart (5 items)                        Group by: (o) Home ( ) Recipient
+ Lake house ----------------------------------------------+  Summary
| Fall 2026  Interior+Exterior  Signature      $1,150 [Edit][x]|  Subtotal      $3,400
| Christmas 2026 Exterior Essential            $  620 [Edit][x]|  First-time    -$340  (why?)
+ Gift: for Sam (sam@example.com) -------------------------+      Multi-season -$120
| Summer 2027 Interior Premium  send on Jun 1  $1,400 [Edit][x]|  Points (500)  -$25
+ Not confirmed ------------------------------------------+      Est. tax/fees  +$212
| Specialty: custom arch  TO BE QUOTED (not in total)      |      Total due     $3,127
+----------------------------------------------------------+      [ Checkout ]
```
Each applied discount shows name and savings; all eligible discounts stack, and when the configured cap binds a "Discount cap applied (max N%)" notice appears with a "(why?)" explanation of which rules were reduced. Points redemption control with available balance; each line shows "earns N points" (tier-based). Lines for non-serviceable homes show error and block checkout. Empty cart: "Your cart is empty. [Browse designs]". Mobile: summary collapses to sticky bottom bar with total + Checkout. Remove has undo toast.

## P-12 Gift purchase
Form: package (existing plan line or chosen package), recipient name/email, message (counter 500), send date picker (today or later), **service-area restrictions notice and the gift terms ("Gifts are non-refundable once sent") shown above the form and again before payment**, with a required checkbox "I understand this gift is non-refundable once sent". Preview of the digital gift card/email. `[Add gift to cart]` disabled with reason until accepted.

## P-13 Checkout
1. **Review & validation**: server revalidation result (availability, price, promotions, sales tax); if anything changed a banner "We updated your cart: ..." lists changes with `[Accept changes]`. If the tax service is unavailable: blocking message "We can't calculate sales tax right now. Please try again shortly." with `[Retry]`; no payment button.
2. **Itemized summary**: lines grouped by home/recipient, subtotal, each discount (+ cap note), points redeemed, **sales tax (by jurisdiction, from the tax service)**, fees, total, all in USD.
3. **Payment option** (radio group, both always shown when eligible): "Pay in full today: $X" or "Pay in installments: $Y today, then per season/year" (cadence selector if both offered), with the **complete schedule table** (date, amount, season) for the selected option.
4. **Auto-renew** (multi-season/year plans only): unchecked checkbox "Renew automatically each year" with renewal terms link; text states it can be turned off any time before the notice date. Default OFF.
5. **Terms**: required checkbox "I accept the payment schedule and renewal terms" (when a schedule or renewal exists); required acknowledgement if any line is to-be-quoted.
6. `[Pay securely]` -> redirects to provider hosted payment page (copy: "You will enter card details on our payment partner's secure page"). No card fields in SPARK.
States: validating (busy), blocked (unserviceable/sold out dates with alternatives), terms unchecked (button disabled with reason), expired quote -> re-quote, tax unavailable (above).

## P-14 Payment return
Pending ("Confirming your payment..." live region, polls session status up to 60 s), Success (order number, booking summary, "Receipt sent to <email>", points to earn, next installment date if any), Failed/cancelled ("No charge was made / your cart is saved" + retry), Timeout ("We'll email you when payment is confirmed"; support link). Order exists only after confirmation.
