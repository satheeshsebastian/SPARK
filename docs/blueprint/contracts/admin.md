# Contract: admin and operations (v1, rev. 2)

Owner stories: US-023, US-024, US-025, US-026, US-006, US-030. Staff realm only; roles and permission matrix in identity contract (LocationCrewManager, LocationAdmin, CentralAdmin). Base path `/api/v1/admin`. **Every endpoint below enforces permission + location scope server-side**; `locationId` filters are intersected with the caller's `locationIds` (AC-070).

## Locations (CentralAdmin; US-006)
| Method | Path | Notes |
|---|---|---|
| GET/POST | `/locations` | `{ name, timeZone (IANA), defaultCapacityUnits, serviceAreas:[{postalCodes[], restrictions}] }`; 422 `AREA_OVERLAP` if a postal code belongs to another active location (AC-069) |
| PUT | `/locations/{id}` | edit; LocationAdmin may edit only `serviceAreas` postal codes within own location (`servicearea.edit`) |
| POST | `/locations/{id}/deactivate`, `/activate` | deactivation stops new bookings, keeps confirmed orders (AC-071) |
| GET/PUT | `/locations/{id}/service-areas`, `/locations/{id}/staff` | scoped |

## Catalog / config (CentralAdmin write; Location roles read)
| Method | Path | Notes |
|---|---|---|
| PUT | `/seasons/{season}/windows/{year}` | `{ opensAt, closesAt, serviceFrom, serviceTo }` |
| POST/PUT | `/designs`, `/designs/{id}` | draft edits |
| POST | `/designs/{id}/publish`, `/designs/{id}/retire` | publish refused 422 `ALT_TEXT_REQUIRED` when any image lacks alt |
| CRUD | `/categories/rooms`, `/categories/exterior`, `/packages`, `/tiers`, `/addons` | |
| PUT | `/pricing/versions` | creates new effective-dated version `{ effectiveFrom, prices, tiers }`; never edits past versions |
| CRUD | `/discount-rules`, `/discount-cap`, `/loyalty-rules` (tier rates), `/gift-terms` | effective-dated, versioned; global |
| GET | `/audit?entity=&from=&to=` | CentralAdmin only |

## Operations (location-scoped)
| Method | Path | Notes |
|---|---|---|
| PUT | `/capacity/{areaId}/{date}` | `{ units }`; 409 if below used; area must belong to caller's location |
| GET | `/bookings?status=&season=&locationId=` | |
| PUT | `/orders/{id}/status` | allowed transitions per order contract |
| GET/PUT | `/specialty-requests`, `/handoffs` | queues for caller's locations; assign, quote (`specialty.quote`), resolve |
| GET/PUT | `/change-requests`, `/change-requests/{id}/decision` | see orders contract (`changerequest.review`) |
| GET | `/installments/past-due` | queue of PAST_DUE schedule items for the caller's locations |
| POST | `/orders/{id}/refunds` | **permission `refund.issue` only** (LocationAdmin own location, CentralAdmin; never LocationCrewManager; pending O-17); `{ amount, reason, lineIds? }`; 422 `GIFT_NON_REFUNDABLE` for sent gifts (AC-079); triggers provider refund + loyalty REVERSAL; audited |

## Reports
`GET /reports/{revenue|bookings|bookings-by-season|sales|discount-usage|gift-redemptions|loyalty-activity}?from=&to=&locationId=&groupBy=location|season&format=json|csv` -> aggregated rows. **Headline measures: `revenue` (net of refunds) and `bookings`** (BMAD-Q15, AC-085); other reports are supporting. Location roles get only their location. No PII beyond ids.

## Audit
Every price, promotion, discount-rule, loyalty-rule and refund change writes `audit_event(actor, role, action, entity, before, after, ts, requestId)`; audit table is append-only (no update/delete permission for the app role).
