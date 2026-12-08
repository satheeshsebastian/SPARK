# Contract: catalog, browse, plan, availability (v1)
Owner stories: US-011, US-012, US-018, US-032 (customer-facing reads). Package administration is in [packages.md](packages.md).

| Method | Path | Notes |
|---|---|---|
| GET | `/catalog/packages` | query `collection, roomType, exteriorArea, style, season, scope=INTERIOR|EXTERIOR|BOTH`; returns published packages inside their window: `{id,name,collection,imageUrl,altText,summary,fromPrice:{interior,exterior}}` |
| GET | `/catalog/packages/{id}` | full detail: both parts, scopes (room types / exterior areas), items with `quantity` and `qualityNote` **per tier**, default rooms N, max rooms, extra-room price per tier, allowed add-ons, restrictions; 404 `PACKAGE_NOT_AVAILABLE` for draft/retired/out-of-window |
| GET | `/catalog/seasons` | open collections and booking windows |
| GET | `/availability?postalCode=` | `{serviceable, locationId?, nextBookableDate?}` |
| GET/POST/PUT/DELETE | `/me/plans/{id}/lines` | plan line `{homeId, season, year, packageId, scope, tierId, rooms, roomTypes[], areas[], addOns[]}`; validated against package rules |
| GET | `/me/home-feed` | personalized packages from preferences, points and eligible offers |

Package listing never exposes DRAFT or RETIRED packages. Detail responses are cacheable per `configVersion`.
