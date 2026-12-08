# Contract: platform (v1)

Owner stories: US-001, US-027. Backward-compatibility rule: `/api/v1` additive changes only; breaking changes need `/api/v2` plus a Blueprint change.

## Conventions
- Base path `/api/v1`, JSON, UTF-8, ISO-8601 UTC timestamps, money as integer minor units + ISO currency (`{ "amount": 12500, "currency": "USD" }`).
- Auth: `Authorization: Bearer <JWT>` (customer realm) or staff realm token; see identity contract.
- Error shape (all 4xx/5xx): `{ "error": { "code": "string", "message": "string", "fields": [{ "field": "string", "message": "string" }], "requestId": "string" } }`.
- Status codes: 200/201/204 success, 400 validation, 401 unauthenticated, 403 forbidden, 404 not found, 409 conflict (capacity, version), 422 business rule, 429 throttled, 5xx server.
- Pagination: `?page=1&pageSize=20` -> `{ items, page, pageSize, total }`. Idempotency: mutating POSTs accept `Idempotency-Key`.
- Correlation: every response carries `X-Request-Id`.

## Endpoints
| Method | Path | Notes |
|---|---|---|
| GET | `/health` | `{ "status": "ok", "version": "x.y.z" }`, unauthenticated, no PII |
| GET | `/config/public` | season windows summary, supported currency, feature flags |

## Web contract (design system)
Components exported from `src/web/src/design-system`: `Button`, `TextField`, `Select`, `Checkbox`, `Form`, `FormError`, `Image` (requires `alt` or `decorative`), `Dialog`, `LiveRegion`. Each form control requires a visible label; `Image` without `alt`/`decorative` fails type check.
