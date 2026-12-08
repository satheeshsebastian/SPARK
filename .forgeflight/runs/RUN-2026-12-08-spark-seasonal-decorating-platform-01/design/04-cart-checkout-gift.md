# Page design 04 — Cart, gift purchase, checkout, payment return

Stories: US-012 (discount display), US-015, US-016, US-017, US-018. UC-010, UC-011, UC-013.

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
Each applied discount shows name and savings; "(why?)" opens rule explanation and expiry. Points redemption control with available balance. Lines for non-serviceable homes show error and block checkout. Empty cart: "Your cart is empty. [Browse designs]". Mobile: summary collapses to sticky bottom bar with total + Checkout. Remove has undo toast.

## P-12 Gift purchase
Form: package (existing plan line or chosen package), recipient name/email, message (counter 500), send date picker (today or later), **service-area restrictions notice shown above the form and again before payment**. Preview of the digital gift card/email. `[Add gift to cart]`.

## P-13 Checkout
1. **Review & validation**: server revalidation result; if anything changed (price, date, capacity) a banner "We updated your cart: ..." lists changes with `[Accept changes]`.
2. **Itemized summary**: lines grouped by home/recipient, subtotal, each discount, points redeemed, taxes, fees, total due now.
3. **Payment schedule & renewal terms** (multi-year only): table (date, amount), renewal text, required checkbox "I accept the payment schedule and renewal terms". Auto-renewal is shown as OFF unless the customer opts in.
4. **Unconfirmed costs**: required acknowledgement checkbox if any line is to-be-quoted.
5. `[Pay securely]` -> redirects to provider hosted payment page (copy: "You will enter card details on our payment partner's secure page"). No card fields in SPARK.
States: validating (busy), blocked (unserviceable/sold out dates with alternatives), terms unchecked (button disabled with reason), expired quote -> re-quote.

## P-14 Payment return
Pending ("Confirming your payment..." live region, polls session status up to 60 s), Success (order number, booking summary, "Receipt sent to <email>", points to earn), Failed/cancelled ("No charge was made / your cart is saved" + retry), Timeout ("We'll email you when payment is confirmed"; support link). Order exists only after confirmation.
