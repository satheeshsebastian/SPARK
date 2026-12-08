# Contract: platform (v1)
Owner stories: US-001, US-030. Base path `/api/v1`; JSON; errors are RFC 7807 ProblemDetails with a stable `code`; OpenAPI is generated from the API and checked in CI.

| Method | Path | Notes |
|---|---|---|
| GET | `/health` | `{ status: "ok", checks: { sqlServer: "ok" } }`; 503 when SQL Server is unreachable; no secrets in the body |
| GET | `/me/features` | feature flags (assistant, gifts, installments, autoRenew) |

Conventions: money is `{ "amount": 1190.00, "currency": "USD" }` (minor units internally); dates ISO 8601 with the location time zone; list endpoints page with `?page&pageSize`; every write accepts `Idempotency-Key`. Web app: `src/web`, tokens in `src/web/src/styles/tokens.css` mirror `docs/designs/prototype/tokens.css`.
