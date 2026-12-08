# Contract: orders (v1)

Owner story: US-020 (consumed by admin/ops stories).

## Order
`order { id, customerId, status: CONFIRMED|SCHEDULED|IN_PROGRESS|COMPLETED|CANCELLED|REFUNDED, lines[], quoteSnapshot (immutable: prices, configVersion, discounts, tax, terms), payments[], schedule[], points{earned,redeemed}, createdAt }`. Line `status` tracks service per home/season.

## Endpoints (customer)
| Method | Path | Notes |
|---|---|---|
| GET | `/me/orders`, `/me/orders/{id}` | own orders only (404 for others) |
| POST | `/me/orders/{id}/change-requests` | `{ type: CHANGE|CANCEL, reason, details }` -> 201 `{ id, policyOutcome:{allowed,feeDue?,message}, status: OPEN }` |
Policy outcome comes from configured cancellation/change policy (open decision O-8).

## Status events
`order.status_changed` -> customer notification (email) and tracking view. Status transitions only forward except staff-authorized corrections (audited).

## Compatibility
`quoteSnapshot` schema versioned (`snapshotVersion`). Orders never recomputed from current catalog.
