# Contract: orders (v1)

Owner stories: US-020 (customer side), US-030 (staff review side); consumed by admin/ops stories.

## Order
`order { id, customerId, status: CONFIRMED|SCHEDULED|IN_PROGRESS|COMPLETED|CANCELLED|REFUNDED, lines[{..., locationId, tier}], quoteSnapshot (immutable: prices, configVersion, discounts, capApplied, tax (tax-service response), terms, paymentMode, schedule), payments[], schedule[], autoRenew{enabled}, points{earned,redeemed}, createdAt }`. Line `status` tracks service per home/season. The order's location(s) are those of its lines; staff see an order if their scope contains any of its lines' locations.

## Endpoints (customer)
| Method | Path | Notes |
|---|---|---|
| GET | `/me/orders`, `/me/orders/{id}` | own orders only (404 for others) |
| POST | `/me/orders/{id}/change-requests` | `{ type: CHANGE|CANCEL, reason, details }` -> 201 `{ id, status: OPEN, message: "Our team will review your request" }`. **No automatic policy outcome, fee or cancellation** (BMAD-Q6); the order is unchanged until approval |
| GET | `/me/orders/{id}/change-requests` | status OPEN|APPROVED|DENIED + staff reason |

## Endpoints (staff; permission `changerequest.review`, location-scoped)
| Method | Path | Notes |
|---|---|---|
| GET | `/admin/change-requests?status=&locationId=` | queue for caller's scope |
| PUT | `/admin/change-requests/{id}/decision` | `{ decision: APPROVE|DENY, reason, applyAs?: { newDate? } }` -> status APPROVED|DENIED; audited; customer emailed. APPROVE+CANCEL sets line(s) `CANCELLED`, releases capacity, creates **no refund** and flags the order `REFUND_REVIEW` for holders of `refund.issue` (AC-074); gifts follow the same rule before send date |

Change request states: OPEN -> APPROVED | DENIED (final); APPROVED -> APPLIED when the change is executed. Wrong-location staff -> 403.

## Status events
`order.status_changed` -> customer notification (email) and tracking view. Status transitions only forward except staff-authorized corrections (audited).

## Compatibility
`quoteSnapshot` schema versioned (`snapshotVersion`). Orders never recomputed from current catalog. The rev. 1 `policyOutcome` response field is removed before implementation (never shipped).
