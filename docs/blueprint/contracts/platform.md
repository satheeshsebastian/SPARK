# Contract: platform (v1)

Owner stories: US-001, US-027. Backward-compatibility rule: `/api/v1` additive changes only; breaking changes need `/api/v2` plus a Blueprint change.

## Conventions (.NET / SQL Server; rev. 2)
- Implementation: ASP.NET Core Web API (current LTS), Clean Architecture (Domain / Application / Infrastructure / Api), OpenAPI generated and checked in at `docs/blueprint/openapi.v1.json` once Forge produces it. JSON via System.Text.Json with camelCase, UTF-8, enums as strings.
- Base path `/api/v1`, ISO-8601 UTC timestamps (`DateTimeOffset` in C#, `datetimeoffset` in SQL Server), local dates (`DateOnly`, `date`) for service dates in the location's time zone. Money as integer minor units + ISO currency (`{ "amount": 12500, "currency": "USD" }`; C# `decimal`/`long` never `double`; SQL `bigint` minor units). **Only USD, country `US` and language `en-US` are accepted at launch** (BMAD-Q10); other values -> 422 `UNSUPPORTED_REGION`.
- Identifiers: GUID (`uniqueidentifier`) in paths; human-facing order/gift numbers are separate.
- Auth: `Authorization: Bearer <JWT>` (customer realm) or staff realm token; see identity contract. Staff tokens carry `roles` and `locationIds`.
- Error shape (all 4xx/5xx; produced by a ProblemDetails-to-contract middleware): `{ "error": { "code": "string", "message": "string", "fields": [{ "field": "string", "message": "string" }], "requestId": "string" } }`.
- Concurrency: aggregates that are edited concurrently (capacity, cart, config) expose an `ETag` from the SQL Server `rowversion`; stale writes -> 409 `VERSION_CONFLICT`.
- Status codes: 200/201/204 success, 400 validation, 401 unauthenticated, 403 forbidden, 404 not found, 409 conflict (capacity, version), 422 business rule, 429 throttled, 5xx server.
- Pagination: `?page=1&pageSize=20` -> `{ items, page, pageSize, total }`. Idempotency: mutating POSTs accept `Idempotency-Key`.
- Correlation: every response carries `X-Request-Id`.

## Endpoints
| Method | Path | Notes |
|---|---|---|
| GET | `/health` | `{ "status": "ok", "version": "x.y.z" }`, unauthenticated, no PII |
| GET | `/config/public` | season windows summary, supported currency (`USD`), feature flags (`assistant`, `gifts`, `installments`, `autoRenew`) |

Health check includes SQL Server connectivity (`degraded` -> 503 on failure) without leaking connection details (AC-001).

## Web contract (design system)
Components exported from `src/web/src/design-system`: `Button`, `TextField`, `Select`, `Checkbox`, `Form`, `FormError`, `Image` (requires `alt` or `decorative`), `Dialog`, `LiveRegion`. Each form control requires a visible label; `Image` without `alt`/`decorative` fails type check.
