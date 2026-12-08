# Contract: admin and operations (v1)

Owner stories: US-023, US-024, US-025, US-026. Staff realm only; role matrix in identity contract. Base path `/api/v1/admin`.

## Catalog / config (admin, operations read)
| Method | Path | Notes |
|---|---|---|
| PUT | `/seasons/{season}/windows/{year}` | `{ opensAt, closesAt, serviceFrom, serviceTo }` |
| POST/PUT | `/designs`, `/designs/{id}` | draft edits |
| POST | `/designs/{id}/publish`, `/designs/{id}/retire` | publish refused 422 `ALT_TEXT_REQUIRED` when any image lacks alt |
| CRUD | `/categories/rooms`, `/categories/exterior`, `/packages`, `/tiers`, `/addons`, `/service-areas` | |
| PUT | `/pricing/versions` | creates new effective-dated version `{ effectiveFrom, prices, tiers }`; never edits past versions |
| CRUD | `/discount-rules`, `/loyalty-rules`, `/gift-terms` | effective-dated, versioned |
| GET | `/audit?entity=&from=&to=` | admin only |

## Operations
| Method | Path | Notes |
|---|---|---|
| PUT | `/capacity/{areaId}/{date}` | `{ units }`; 409 if below used |
| GET | `/bookings?status=&season=` | |
| PUT | `/orders/{id}/status` | allowed transitions per order contract |
| GET/PUT | `/specialty-requests`, `/handoffs`, `/change-requests` | queues; assign, quote, resolve |
| POST | `/orders/{id}/refunds` | admin only; `{ amount, reason }`; triggers payment provider refund + loyalty REVERSAL; audited |

## Reports
`GET /reports/{bookings-by-season|sales|discount-usage|gift-redemptions|loyalty-activity}?from=&to=&format=json|csv` -> aggregated rows; no PII beyond ids.

## Audit
Every price, promotion, discount-rule, loyalty-rule and refund change writes `audit_event(actor, role, action, entity, before, after, ts, requestId)`; audit table is append-only (no update/delete permission for the app role).
