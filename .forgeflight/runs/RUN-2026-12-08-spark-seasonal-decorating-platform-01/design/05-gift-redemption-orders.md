# Page design 05 — Gift redemption and orders

Stories: US-019, US-020. UC-012, UC-014.

## P-15 Gift redemption (recipient, no account required until confirm)
```
+ You've received a gift from Alex! ------------------+
| "Happy new home! Enjoy..."  (gift message)           |
| Summer 2027 - Exterior - Signature                   |
| 1. Confirm service address  [address form]  [Check]  |
| 2. Pick a date              [calendar: available only]|
| [ Confirm booking ]                                  |
+------------------------------------------------------+
```
Address outside service area -> inline message with the stated restrictions and contact link; calendar shows only dates with capacity (unavailable dates have text hints, not just colour). Invalid/expired/used link -> error page with "Contact support" and no booking form. Success -> booking summary and confirmation email. Mobile: steps stack; calendar is a list of available dates alternative for screen readers.

## P-16 My orders
List: order number, date, total, status chip (Confirmed, Scheduled, In progress, Completed, Cancelled, Refunded), points earned/redeemed. Empty: "No orders yet".

## P-17 Order detail and tracking
Timeline per line (home/season): Confirmed -> Scheduled (date) -> In progress -> Completed. Itemized price from the order's own snapshot (labelled "price at purchase"), payment schedule status for multi-year, points earned/redeemed, receipt download. `[Request change]` / `[Request cancellation]` opens a dialog: type, reason, details; shows the policy outcome text (e.g., fees) before submit; submitted requests appear with status Open/Resolved. Timeline is an ordered list with text status, not colour alone.
