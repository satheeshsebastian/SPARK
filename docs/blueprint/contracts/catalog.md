# Contract: catalog, plans, availability (v1)

Owner stories: US-006, US-007, US-008, US-009, US-010, US-014 (read-only).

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
| GET | `/availability?homeId=&season=&year=` | `{ serviceable, reason?, nextBookableDate?, restrictions[] }` |
| GET | `/availability/dates?homeId=&season=&year=` | dates with remaining capacity |
| POST | `/plans` | create plan line `{ homeId, season, year, scope:{interior?{rooms:[{roomType,count}]}, exterior?{areas[]}}, tierId, designAssignments:[{space, designId}], addOnIds[], specialty?{text} }` |
| PUT/DELETE | `/plans/{lineId}` | |
| POST | `/plans/{lineId}/specialty` | sets `requiresCustomQuote=true`, `unconfirmedCosts[]` |

Plan line validation errors (422): `SEASON_CLOSED`, `NOT_SERVICEABLE`, `DESIGN_NOT_ELIGIBLE` (with restriction reason), `ROOM_COUNT_INVALID`.
Personalization: `GET /me/home-feed` -> `{ picks[], offers[], pointsBalance }` (offers/points from pricing contract).

## Data (logical)
`season_window`, `design`, `design_image`, `service_area(id, postalCodes[]|polygon, restrictions)`, `capacity(areaId, date, units, used)`, `plan_line`.

## Compatibility
Additive fields only within v1. Design `version` increments on publish; plan lines store `designVersion`.
