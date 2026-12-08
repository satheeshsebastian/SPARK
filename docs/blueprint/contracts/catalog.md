# Contract: catalog, plans, availability (v1)

Owner stories: US-014 (availability), US-007, US-008, US-009, US-010, US-029 (read-only).

## Reference data
- `season`: `FALL|SPRING|CHRISTMAS|SUMMER` with per-year `bookingWindow { opensAt, closesAt }` and `serviceDates { from, to }`.
- `roomType`, `exteriorArea` (entryway, porch, yard, ...), `style`: admin managed.
- `design { id, title, season, spaces[{kind:interior|exterior, roomType|exteriorArea}], styles[], inclusions[], applicableTiers[], addOns[], restrictions[], images[{url, alt, order}], status: draft|published|retired, version }`.

## Endpoints
| Method | Path | Notes |
|---|---|---|
| GET | `/seasons?year=` | windows + `open: boolean` + `opensAt` |
| GET | `/designs?season=&roomType=&exteriorArea=&style=&page=` | published only; response includes `total` |
| GET | `/designs/{id}` | inclusions, tiers, addOns, restrictions, images with alt |
| GET | `/availability?homeId=&season=&year=` | `{ serviceable, reason?, location?{id,name,timeZone}, nextBookableDate?, restrictions[] }`; location chosen by the postal code's service area (one location per area; ASSUMPTION-005) |
| GET | `/availability/dates?homeId=&season=&year=` | dates with remaining capacity **of the serving location** |
| POST | `/plans` | create plan line `{ homeId, season, year, scope:{interior?{rooms:[{roomType,count}]}, exterior?{areas[]}}, tierId, designAssignments:[{space, designId}], addOnIds[], specialty?{text} }` |
| PUT/DELETE | `/plans/{lineId}` | |
| POST | `/plans/{lineId}/specialty` | sets `requiresCustomQuote=true`, `unconfirmedCosts[]` |

Plan line validation errors (422): `SEASON_CLOSED`, `NOT_SERVICEABLE`, `DESIGN_NOT_ELIGIBLE` (with restriction reason), `ROOM_COUNT_INVALID`, `UNSUPPORTED_REGION` (non-US address). A plan line stores the `locationId` resolved from its home at creation and revalidated at checkout.
Personalization: `GET /me/home-feed` -> `{ picks[], offers[], pointsBalance }` (offers/points from pricing contract).

## Data (logical)
`location(id,name,timeZone,status)`, `season_window`, `design`, `design_image`, `service_area(id, locationId, postalCodes[], restrictions)` (postal code unique across active locations), `capacity(locationId, areaId, date, units, used, rowversion)`, `plan_line(locationId)`.

## Compatibility
Additive fields only within v1. Design `version` increments on publish; plan lines store `designVersion`.
