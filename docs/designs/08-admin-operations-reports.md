> **Superseded for visuals (rev. 3).** The clickable HTML prototype in [prototype/index.html](prototype/index.html) is the visual and flow source of truth (ADR-019). This document is kept as a written spec; where they differ, the prototype and screens.json win.

# Page design 08 — Admin: operations and reports

Stories: US-025, US-026. UC-019, UC-020.

## A-07 Capacity calendar
Location switcher applies. Month grid per service area of the selected location: each day shows used/total units and colour + text (e.g. "8/10"). Click day -> edit capacity (cannot set below used; error text). Filter by area and season. Mobile: list view by week.

## A-08 Bookings and orders
Table (rows limited to the caller's location scope): order, customer (contact masked except booking essentials for Crew Managers), home/area, location, season, date, status, flags (specialty, change request, refund review, past-due installment). Filters: status, season, date range, location (Central Admin). Order detail: lines, quote snapshot, payment schedule, status control (`Scheduled -> In progress -> Completed` with allowed next states only), notes, history. `[Issue refund]` is visible only to roles with `refund.issue` (Location Admin own location, Central Admin; hidden for Crew Manager): amount, reason, loyalty adjustment preview, confirm dialog, audited. For a sent gift the button is disabled with "Gifts are non-refundable once sent".

## A-09 Queues
Tabs: Specialty requests (assign, enter quote, send to customer), **Change/cancellation requests** (order, request type, customer reason, order status; `[Approve]` / `[Deny]` with required reason, location admins and central only; approving a cancellation shows "No refund is created; an admin can review a refund separately"), Past-due installments, Assistant handoffs (conversation summary, reason, reply, resolve). SLA indicator text (e.g., "Waiting 3h").

## A-10 Reports and dashboard
```
Headline:  Revenue (net of refunds) $ ...    Bookings ...      [Location v] [Season v] From [date] To [date] [Run]
Report [Revenue by location v]  [Export CSV]
+ Table ----------------------------+  + Chart (with data table alternative) +
| Location | Bookings | Revenue      |  |  bars per location / season          |
```
Headline tiles are **revenue and bookings only** (BMAD-Q15). Supporting reports: bookings by season, discount usage, gift redemptions, loyalty activity. Empty state "No data in this range". Every chart has an adjacent accessible table. Location roles see only their location.

## Responsive and role behaviour
Admin tuned for tablet and desktop; mobile supports queues and order status. Role-based action visibility with server-side enforcement (UI hiding is not security).
