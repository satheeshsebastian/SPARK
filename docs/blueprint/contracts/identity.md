# Contract: identity, homes, preferences, privacy (v1)

Owner stories: US-002, US-003, US-004, US-005, US-028 (availability lives in the catalog contract; locations in the admin contract). Common conventions: platform contract.

## Realms and roles (rev. 2; BMAD-Q9)
- Realm `customer`: single role `customer` (one account type; residential homeowners).
- Realm `staff`: roles `LocationCrewManager`, `LocationAdmin`, `CentralAdmin`. Tokens carry `realm`, `roles` and `locationIds[]` (empty for CentralAdmin = all locations). Staff endpoints reject customer tokens (403). Deny by default. Every staff query is filtered by `locationIds` unless the caller is `CentralAdmin` (ADR-013); a resource outside scope returns 404 (list) or 403 (direct id) with no data (AC-070).
- Permission matrix (data, configurable; ASSUMPTION-011, ASSUMPTION-006, open decision O-17):

| Permission | LocationCrewManager | LocationAdmin | CentralAdmin |
|---|---|---|---|
| `bookings.read/update`, `orders.status.update`, `capacity.edit` (own location) | yes | yes | yes (all) |
| `specialty.quote`, `handoff.reply` (own location) | no (read only) | yes | yes |
| `changerequest.review` | no | yes (own location) | yes |
| `staff.manage` (crew managers) | no | yes (own location, crew managers only) | yes (all roles) |
| `servicearea.edit` | no | postal codes within own location | yes |
| `refund.issue` | **never** | yes, own location (pending O-17) | yes |
| `pricing/discount/loyalty/gift-terms.edit`, `catalog.edit`, `season.edit`, `location.manage`, `audit.read` | no | no (catalog read) | yes |
| `reports.read` | own location | own location | all |
Customer PII visible to Crew Managers is limited to booking essentials (AC-086).

## Endpoints (customer)
| Method | Path | Request | Response |
|---|---|---|---|
| POST | `/auth/register` | `{ email, password, name }` | 201 `{ id }`; verification email queued |
| POST | `/auth/verify` | `{ token }` | 204 |
| POST | `/auth/login` | `{ email, password }` | 200 `{ accessToken, expiresIn, refreshToken }`; 401 generic; 429 after 5 failures |
| POST | `/auth/refresh`, `/auth/logout` | | |
| GET/PUT | `/me` | `{ name, phone, marketingOptIn }` | profile |
| GET/POST | `/me/homes` | `{ label, address{line1,line2,city,region(US state),postalCode,country:"US"}, homeType, sizeSqFt, rooms[], exteriorAreas[] }` | home with `id`, `serviceable`, `locationId?`, `locationName?` |
| PUT/DELETE | `/me/homes/{homeId}` | | 409 if home referenced by a confirmed upcoming booking (delete) |
| GET/PUT | `/me/preferences` | `{ roomTypes[], styles[], colors[], specialRequests }` | preferences |
| POST | `/me/data-export`, `/me/delete-request` | | 202 request id |

## Endpoints (staff auth)
`POST /staff/auth/login` (MFA required, O-10), `GET /staff/me` -> `{ id, name, roles[], locations:[{id,name}] }`.
`GET/POST /admin/staff`, `PUT/DELETE /admin/staff/{id}` (permission `staff.manage`; LocationAdmin may only create/deactivate `LocationCrewManager` in own location: else 403 `ROLE_NOT_ASSIGNABLE`; every change audited; AC-072).

## Data (logical, SQL Server)
`customer(id,email,passwordHash,name,phone,status,createdAt)`, `home(id,customerId,label,addressEnc,postalCode,state,locationId NULL,homeType,sizeSqFt)`, `preference(customerId,roomTypes,styles,colors,notes)`, `staff_user(id,email,mfa,status)`, `staff_role_assignment(staffId,role,locationId NULL)`, `permission_matrix(role,permission)`, `audit_event(id,actor,action,entity,before,after,ts)`.
Encryption: address, phone and notes encrypted at rest (field-level); passwords hashed with a salted adaptive hasher; PII never logged.

## Migration
New schema via EF Core migrations (expand only); rollback = drop schema in non-production; production rollback via restore from backup + forward-fix.
