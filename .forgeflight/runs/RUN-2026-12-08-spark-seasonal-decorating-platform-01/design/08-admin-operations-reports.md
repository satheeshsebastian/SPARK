# Page design 08 — Admin: operations and reports

Stories: US-025, US-026. UC-019, UC-020.

## A-07 Capacity calendar
Month grid per service area: each day shows used/total units and colour + text (e.g. "8/10"). Click day -> edit capacity (cannot set below used; error text). Filter by area and season. Mobile: list view by week.

## A-08 Bookings and orders
Table: order, customer (masked for support role), home/area, season, date, status, flags (specialty, change request). Filters: status, season, date range. Order detail: lines, quote snapshot, payments, status control (`Scheduled -> In progress -> Completed` with allowed next states only), notes, history. `[Issue refund]` (admin only): amount, reason, shows loyalty adjustment preview, confirm dialog; recorded in audit.

## A-09 Queues
Tabs: Specialty requests (assign, enter quote, send to customer), Change/cancellation requests (policy outcome, approve/deny), Assistant handoffs (conversation summary, reason, reply, resolve). SLA indicator text (e.g., "Waiting 3h").

## A-10 Reports
```
Report [Bookings by season v]  From [date] To [date]  [Run] [Export CSV]
+ Table ----------------------------+  + Chart (with data table alternative) +
| Season | Bookings | Sales          |  |  bars: Fall Spring Christmas Summer |
```
Reports: bookings by season, sales, discount usage, gift redemptions, loyalty activity. Empty state "No data in this range". Every chart has an adjacent accessible table.

## Responsive and role behaviour
Admin tuned for tablet and desktop; mobile supports queues and order status. Role-based action visibility with server-side enforcement (UI hiding is not security).
