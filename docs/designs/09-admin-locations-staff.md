> **Superseded for visuals (rev. 3).** The clickable HTML prototype in [prototype/index.html](prototype/index.html) is the visual and flow source of truth (ADR-019). This document is kept as a written spec; where they differ, the prototype and screens.json win.

# Page design 09 — Admin: locations and staff (new, rev. 2)

Stories: US-006, US-030 (staff part). UC-025, UC-026, UC-027 (queue in page 08 A-09). BMAD-Q2, Q3, Q9. Staff realm only.

## A-11 Locations (Central Admin)
```
+ Locations ---------------------------------------------- [ + Add location ] +
| Name            Time zone         Service areas   Capacity/day  Status        |
| Austin TX       America/Chicago   3 (14 ZIPs)     10            Active [Edit]  |
| Reno NV         America/Los_Angeles 1 (6 ZIPs)    8             Active [Edit]  |
+-----------------------------------------------------------------------------+
```
Add/Edit location form: name, IANA time zone select, default capacity units, service areas (name, ZIP list or paste/upload, restrictions text). Overlap check inline: "ZIP 78701 already belongs to Austin TX" (blocking, AC-069). `[Deactivate]` confirm dialog: "New bookings stop; confirmed orders are unaffected." (AC-071). Empty: "Add your first location". States per design system. Mobile: cards, edit in full-screen dialog.

## A-12 Location staff (Location Admin for own location; Central Admin for all)
Table: name, email, role (Location Crew Manager / Location Admin), location, status, MFA status. `[Add crew manager]` form: name, email, role (Location Admin sees only "Location Crew Manager"), location (fixed for Location Admin). `[Deactivate]` confirm. Central Admin may assign Location Admin and move assignments. All changes audited and shown in the history column. Attempts beyond permission show "You can't assign this role" (server 403 `ROLE_NOT_ASSIGNABLE`).

## Accessibility
Tables with headers and `aria-sort`; forms follow design system; time zone and role selects have labels; deactivation dialogs trap focus.
