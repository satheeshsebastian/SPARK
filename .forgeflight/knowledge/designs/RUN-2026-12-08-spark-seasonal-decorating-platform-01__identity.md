# Contract: identity, homes, preferences, privacy (v1)

Owner stories: US-002, US-003, US-004, US-005, US-028 (availability lives in the catalog contract). Common conventions: platform contract.

## Realms and roles
- Realm `customer`: role `customer`. Realm `staff`: roles `admin`, `operations`, `support`. Tokens carry `realm` and `roles`; staff endpoints reject customer tokens (403). Deny by default.
- Permission matrix (staff): admin = all; operations = catalog read, capacity, bookings, specialty requests, order status; support = read orders/customers (masked), handoff queue, change requests; refunds and price/promotion changes = admin only (assumption, open decision O-9).

## Endpoints (customer)
| Method | Path | Request | Response |
|---|---|---|---|
| POST | `/auth/register` | `{ email, password, name }` | 201 `{ id }`; verification email queued |
| POST | `/auth/verify` | `{ token }` | 204 |
| POST | `/auth/login` | `{ email, password }` | 200 `{ accessToken, expiresIn, refreshToken }`; 401 generic; 429 after 5 failures |
| POST | `/auth/refresh`, `/auth/logout` | | |
| GET/PUT | `/me` | `{ name, phone, marketingOptIn }` | profile |
| GET/POST | `/me/homes` | `{ label, address{line1,line2,city,region,postalCode,country}, homeType, sizeSqFt, rooms[], exteriorAreas[] }` | home with `id`, `serviceable` |
| PUT/DELETE | `/me/homes/{homeId}` | | 409 if home referenced by a confirmed upcoming booking (delete) |
| GET/PUT | `/me/preferences` | `{ roomTypes[], styles[], colors[], specialRequests }` | preferences |
| POST | `/me/data-export`, `/me/delete-request` | | 202 request id |

## Endpoints (staff auth)
`POST /staff/auth/login` (MFA required, open decision O-10), `GET /staff/me`.

## Data (logical)
`customer(id,email,passwordHash,name,phone,status,createdAt)`, `home(id,customerId,label,addressEnc,postalCode,homeType,sizeSqFt)`, `preference(customerId,roomTypes,styles,colors,notes)`, `staff_user(id,email,roles,mfa)`, `audit_event(id,actor,action,entity,before,after,ts)`.
Encryption: address, phone and notes encrypted at rest (field-level); passwords Argon2id; PII never logged.

## Migration
New schema (expand only); rollback = drop schema in non-production; production rollback via restore from backup + forward-fix.
