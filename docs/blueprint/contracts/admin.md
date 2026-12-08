# Contract: admin, operations, reports (v2)
Owner stories: US-006, US-010, US-027, US-028, US-029 (package catalog administration is in [packages.md](packages.md)).

| Method | Path | Notes |
|---|---|---|
| GET/POST/PUT | `/admin/locations[/{id}]` | Central Admin; name, time zone, service areas (postal codes, overlaps rejected 409), active flag |
| GET/POST/PUT | `/admin/seasons` | season windows: booking opens/closes, service window per collection and year |
| GET/PUT | `/admin/pricing/config` | add-on and fee prices, gift terms text, discount rules and cap, loyalty rules; effective-dated versions; confirmed orders unaffected (AC-088) |
| GET | `/admin/audit` | append-only entries for price, package, promotion, refund changes (who, what, before/after, when) |
| GET/PUT | `/staff/capacity` | per location, area, date; scoped; overbooking blocked 409 |
| GET | `/staff/bookings`, `/staff/orders` | scoped; crew managers see no financial detail (AC-094) |
| GET | `/staff/reports/revenue-bookings` | `?from&to&locationId&season` -> revenue (net of refunds) and bookings |
| GET | `/staff/reports/packages` | `?groupBy=package|part|tier&from&to&locationId` -> bookings and revenue from order snapshots; extra-room and add-on revenue as separate columns (AC-097) |
| GET/POST | `/staff/accounts` | Location Admin manages crew managers of own location |

All staff endpoints enforce role + location scope and return 403 otherwise.
