# Contract: identity, homes, preferences, roles (v1)
Owner stories: US-002, US-003, US-004, US-005, US-031. Separate customer and staff realms (ADR-005).

| Method | Path | Notes |
|---|---|---|
| POST | `/auth/register` | `{email,password,name}` -> 202; verification email; password policy 422 `PASSWORD_POLICY` |
| POST | `/auth/verify` | `{token}` |
| POST | `/auth/signin` | -> `{accessToken, refreshToken}`; 5 failures lock the account 15 min (429 `THROTTLED`) |
| POST | `/auth/refresh`, `/auth/signout` | refresh rotation |
| POST | `/staff/auth/signin` | staff realm with MFA; token carries `roles[]` and `locationIds[]` |
| GET/PUT | `/me/profile` | contact details |
| GET/POST/PUT/DELETE | `/me/homes[/{id}]` | `{address(US), homeType, size, notes}`; response includes `serviceable` and `locationId` |
| GET/PUT | `/me/preferences` | room types, styles, colors, special requests |
| POST | `/me/privacy/export`, `/me/privacy/delete` | async jobs |

Staff roles: `LOCATION_CREW_MANAGER`, `LOCATION_ADMIN`, `CENTRAL_ADMIN`. Authorization is role + location scope, deny by default; a customer token on `/staff/*` -> 403.
