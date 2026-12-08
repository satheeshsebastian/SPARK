# Acceptance criteria

Given/When/Then, one owning story each (112 ACs). Test level and evidence are recorded in Probe. Package-model ACs: AC-020..AC-026, AC-028..AC-031, AC-035..AC-043, AC-060, AC-061, AC-073, AC-074, AC-078, AC-081, AC-082, AC-097.

## US-001 .NET solution, React app, CI and health check with SQL Server connectivity

- **AC-001** Given a fresh checkout, When `dotnet restore/build/test` and the web `npm ci/build/test` run, Then the API and web app build and `GET /api/v1/health` returns status ok with a SQL Server connectivity check. (Q13) _(decisions: D-001, D-018)_

## US-002 Register and sign in

- **AC-002** Given a visitor submits a valid email and a compliant password, When they register, Then a customer account is created and a verification email is queued. _(decisions: D-005)_
- **AC-003** Given a registered customer enters valid credentials, When they sign in, Then a session starts and they land on the personalized home page. _(decisions: D-005)_
- **AC-004** Given five consecutive failed sign-in attempts for one account, When a sixth attempt is made, Then it is throttled and the response shows a generic message that does not reveal whether the email exists. _(decisions: D-005)_

## US-003 Role- and location-based access, customer/staff separation

- **AC-005** Given a signed-in customer token, When it requests any staff endpoint, Then the API returns 403 and no staff data. _(decisions: D-005, D-015)_
- **AC-006** Given a staff user with the Location Crew Manager role, When they attempt a refund, a price change, a package change or a discount/loyalty rule change, Then the action is denied with 403 and the denial is logged. (Q7, Q9) _(decisions: D-005, D-015)_

## US-004 Profile and multiple US homes

- **AC-007** Given a signed-in customer edits contact details, When they save, Then the new values persist and display after reload. _(decisions: D-011, D-017)_
- **AC-008** Given a customer adds a US home with address, home type and size, When they save, Then the home appears in the list and can be edited or removed; a non-US country or state is rejected with a field error. (Q10) _(decisions: D-011, D-017)_
- **AC-009** Given a customer has several homes, When they select a home in any flow, Then only that home is used for the package selections being configured. _(decisions: D-011, D-017)_

## US-005 Decorating preferences

- **AC-010** Given a customer sets room types, favorite styles, colors and special requests, When they save, Then the preferences persist and can be updated at any time. _(decisions: D-011)_

## US-006 Locations, service areas and location-scoped access

- **AC-011** Given a Central Admin, When they create a location with name, time zone, service-area postal codes and default capacity, Then it is saved and its postal codes are used for availability; a postal code already owned by another active location is rejected with 422 `AREA_OVERLAP`. (Q3, ASSUMPTION-005) _(decisions: D-013)_
- **AC-012** Given staff assigned to Location A, When they request bookings, capacity, orders, queues or reports of Location B (by id or list), Then the API returns 403/404 with no Location B data, while a Central Admin sees all locations. (Q3, Q9) _(decisions: D-013)_
- **AC-013** Given a Central Admin deactivates a location, When customers check availability, Then its service areas stop being serviceable for new bookings and its existing confirmed orders are unchanged. _(decisions: D-013)_

## US-007 Catalog items: manage decor items (wreath, garland, lights, centerpiece)

- **AC-014** Given an authorized Central Admin, When they create or edit a catalog item with SKU, name, category, unit, image and alt text, Then it is saved as a versioned catalog entry and an audit entry is written. (Q21) _(decisions: D-020, D-006)_
- **AC-015** Given a catalog item SKU that already exists, When an admin creates another item with the same SKU, Then the API returns 422 `SKU_EXISTS` and nothing is saved. _(decisions: D-020)_
- **AC-016** Given a catalog item used by a published package, When an admin tries to retire it, Then the API returns 409 `ITEM_IN_USE` listing the packages, and the item stays active until the packages are changed. (Q21) _(decisions: D-020, D-023)_

## US-008 Service tiers, categories and add-ons configuration

- **AC-017** Given an authorized Central Admin, When they configure the Essential, Signature and Premium tiers with name, description and quality rules, Then the tiers are saved and used by new package quotes. (Q21) _(decisions: D-020, D-006)_
- **AC-018** Given an authorized Central Admin, When they define an add-on as an optional catalog item with price, maximum quantity and the packages or collections where it is allowed, Then it is offered only for those packages and used by new quotes. (Q21) _(decisions: D-020, D-006)_
- **AC-019** Given an authorized Central Admin, When they manage room types and exterior area categories (for example living room, dining room, bedroom, entryway, porch, yard), Then they become selectable in packages and the customer plan builder. _(decisions: D-020)_

## US-009 Package administration: parts, items per tier, default rooms, extra-room price, windows, publish and retire

- **AC-020** Given an authorized Central Admin, When they create a package for a collection (Fall, Spring, Christmas or Summer) with an Interior part and an Exterior part, Then each part stores its own items, and the package is saved as DRAFT with an audit entry. (Q18, Q19) _(decisions: D-020, D-023)_
- **AC-021** Given a package part, When the admin adds catalog items with a quantity and a quality note for each of the three tiers, Then the contents are saved per tier and the package detail later shows the same quantities. (Q21) _(decisions: D-020, D-024)_
- **AC-022** Given the Interior part of a package, When the admin sets the default room count N, the maximum rooms, the allowed room types and the extra-room price per tier, Then the values are saved and used by the quote for new orders. (Q20) _(decisions: D-021, D-024)_
- **AC-023** Given the Exterior part of a package, When the admin defines areas such as entryway, porch and yard each with its included items, Then the areas are saved and shown to customers; an area may be marked optional with its own price. (Q19) _(decisions: D-020, D-024)_
- **AC-024** Given a package, When the admin sets the Interior and Exterior price for each tier, Then the part prices are stored as separate versioned rows and take effect at their effective date. (Q19) _(decisions: D-024, D-006)_
- **AC-025** Given a DRAFT package, When the admin publishes it, Then it appears in the catalog only if every enabled part has items for all three tiers, a default room count, an extra-room price, image alt text and a seasonal window; otherwise publishing is refused with the list of missing items. _(decisions: D-023)_
- **AC-026** Given a published package, When the admin retires it, Then it disappears from the catalog and the assistant, new quotes are refused, and existing carts show it as unavailable while confirmed orders and reports still show it. _(decisions: D-023, D-022)_

## US-010 Seasons and booking windows

- **AC-027** Given an authorized Central Admin, When they set season dates and booking windows, Then storefront season availability reflects the windows. _(decisions: D-006)_

## US-011 Package catalog, gallery filters and package detail with contents per tier

- **AC-028** Given published packages in the four collections, When a customer opens the package catalog, Then packages are grouped by collection with name, image, starting price per part and tiers, and only packages inside an open booking window are bookable. (Q18) _(decisions: D-020, D-010)_
- **AC-029** Given published packages and their images, When the customer filters the gallery by season, room type, exterior area and style, Then only matching packages show with a result count. _(decisions: D-020, D-010)_
- **AC-030** Given a customer opens a package, When the detail view loads, Then it shows the Interior and Exterior parts, each with its items and quantities for the selected tier, the default room count, the extra-room price, add-ons and restrictions, and every image has descriptive alt text. (Q19, Q21) _(decisions: D-020, D-024)_
- **AC-031** Given the package detail view, When the customer switches between Essential, Signature and Premium, Then the item quantities, quality notes and part prices update to that tier without a page reload. (Q21) _(decisions: D-020, D-024)_

## US-012 Seasonal plan builder: home, seasons, years and package per season

- **AC-032** Given the four collections Fall, Spring, Christmas and Summer, When the plan builder loads, Then only seasons inside an open booking window are selectable and closed seasons show their opening date. _(decisions: D-006)_
- **AC-033** Given a customer selects several seasons across one or more years for a home, When they add them, Then each season and year becomes its own plan line with one package chosen for it. _(decisions: D-020)_
- **AC-034** Given a plan line for one season, When the customer picks a package, Then only published packages of that collection are offered and a package outside its seasonal window is rejected with its restriction reason. _(decisions: D-020, D-023)_

## US-013 Package configuration: interior/exterior/both, room count and types, exterior areas

- **AC-035** Given a package on a plan line, When the customer chooses interior only, exterior only or both, Then each part is configured independently, an unselected part adds no items or price, and at least one part must be selected. (Q19) _(decisions: D-024, D-020)_
- **AC-036** Given the Interior part is selected, When the configurator opens, Then the default room count N of the package is preselected, the customer chooses a room type for each room from the allowed types, and the base interior price already includes those N rooms. (Q20) _(decisions: D-021)_
- **AC-037** Given the customer increases the room count above N, When each additional room is added, Then the price increases by the extra-room price of the chosen tier for each additional room, the room count cannot exceed the maximum rooms, and the breakdown shows N included rooms plus the extra rooms. (Q20) _(decisions: D-021, D-024)_
- **AC-038** Given the default room count N, When the customer tries to lower the room count below N, Then the configurator keeps N, explains that N rooms are included in the price and the price does not decrease. (Q20, O-23) _(decisions: D-021)_
- **AC-039** Given the Exterior part is selected, When the configurator shows the areas (entryway, porch, yard), Then the included areas are listed with their items, optional areas can be added at their own price, and the chosen areas are stored on the plan line. (Q19) _(decisions: D-020, D-024)_

## US-014 Tier and add-on selection with live package pricing

- **AC-040** Given the tiers Essential, Signature and Premium are configured, When the customer views them for a package part, Then each tier lists its item quantities, quality notes and inclusions. (Q21) _(decisions: D-020, D-002)_
- **AC-041** Given add-ons allowed for the package, When the customer adds an add-on with a quantity, Then it is priced separately from the package parts, shown as its own line, and rejected above its maximum quantity. (Q21) _(decisions: D-020, D-002)_
- **AC-042** Given a configured plan line, When the part selection, room count, room types, exterior areas, tier or add-ons change, Then the itemized price (Interior, extra rooms, Exterior, add-ons) is recalculated and displayed with the new total in USD. (Q19, Q20) _(decisions: D-002, D-024, D-021)_
- **AC-043** Given any selection, When the server prices it, Then price = selected part tier prices + extra rooms x extra-room price + add-ons, every figure is computed only by the server pricing engine, and the same selection always returns the same price. (Q19, Q20) _(decisions: D-002, D-024, D-021)_

## US-015 Specialty requests and custom quote flag

- **AC-044** Given a customer submits a specialty décor or accommodation request on a package line, When it is saved, Then the line is flagged as requiring a custom quote and the request is attached to it. _(decisions: D-002)_
- **AC-045** Given a cart line has unconfirmed costs, When the cart or checkout renders, Then those costs are labelled to be quoted, are excluded from the payable total, and the customer must acknowledge before committing. _(decisions: D-002)_

## US-016 Discount engine: all eligible stack up to a cap

- **AC-046** Given first-time, multi-season, multi-year and multi-home discount rules, When a cart of package lines qualifies, Then each applied discount is shown by name with its savings amount before payment. _(decisions: D-002, D-016)_
- **AC-047** Given eligibility and expiration rules, When a cart is priced, Then only eligible unexpired discounts apply and all of them stack (no exclusivity groups). (Q12) _(decisions: D-002, D-016)_
- **AC-048** Given the same cart of package lines, When it is priced through the storefront and through the assistant, Then the totals and applied discounts are identical. _(decisions: D-002, D-016, D-004)_
- **AC-049** Given eligible discounts whose sum exceeds the configured cap, When a cart is priced, Then the total discount equals the cap, reduction applies in ascending rule priority, each discount shows its actual savings, and a "cap applied" flag is returned; with the cap raised the full stack applies. (Q12) _(decisions: D-002, D-016)_

## US-017 Tier-based loyalty points ledger and redemption

- **AC-050** Given an eligible order line whose service is marked complete, When completion is recorded, Then points = eligible amount x the configured earn rate of that line's service tier are credited to the loyalty ledger and shown on the order. (Q11) _(decisions: D-007)_
- **AC-051** Given a customer with enough points, When they redeem points for an eligible reward or discount, Then the balance decreases and the points redeemed are shown on the order. _(decisions: D-007)_
- **AC-052** Given an order with points earned or redeemed, When a refund is processed, Then earned points are reversed and redeemed points are restored in the ledger. _(decisions: D-007)_
- **AC-053** Given a signed-in customer, When they open loyalty, Then the current balance and dated activity history are shown. _(decisions: D-007)_
- **AC-054** Given the same eligible amount in Essential, Signature and Premium lines with configured rates, When points are computed, Then a higher tier never earns fewer points than a lower tier, and changing a tier rate affects only orders completed after its effective date. (Q11) _(decisions: D-007, D-006)_

## US-018 Service availability by address and serving location

- **AC-055** Given a home address whose postal code is in an active service area of a location, When availability is checked, Then the home shows as serviceable, shows its serving location name and its next bookable date from that location's capacity. (Q3) _(decisions: D-008, D-013)_
- **AC-056** Given a home address outside every service area, When availability is checked, Then the customer sees a not-serviceable message before checkout and cannot check out package lines for that home. _(decisions: D-008, D-013)_

## US-019 Single cart of package lines grouped by home or recipient

- **AC-057** Given one cart, When the customer adds package selections for different homes, seasons, years and gift recipients, Then all are kept in the same cart. _(decisions: D-002)_
- **AC-058** Given a cart with mixed package lines, When the customer switches the grouping, Then lines are grouped by home or by recipient with subtotals. _(decisions: D-002)_
- **AC-059** Given cart lines, When the customer adds, edits or removes a line, Then the cart totals and applied discounts update immediately. _(decisions: D-002)_
- **AC-060** Given a package line in the cart, When the cart renders, Then the line shows package name, season and year, parts taken, tier, room count and types, exterior areas and add-ons, and Edit reopens the configurator with those values. (Q18..Q20) _(decisions: D-002, D-020)_
- **AC-061** Given a package in the cart was retired or its window closed after it was added, When the cart renders or checkout starts, Then the line is marked unavailable, excluded from the total, and the customer is asked to remove or replace it. _(decisions: D-023)_

## US-020 Gift a package with non-refundable terms

- **AC-062** Given a package gift, When the purchaser selects the package, part, tier and room count and enters recipient email, a gift message and a send date and pays, Then the gift is stored with that package selection and the digital gift is sent on the send date. (Q18) _(decisions: D-009, D-020)_
- **AC-063** Given service-area restrictions and gift terms exist, When the purchaser starts a gift purchase, Then the restrictions and the "non-refundable once sent" terms are shown before any payment and the terms must be accepted. (Q8) _(decisions: D-009)_

## US-021 Checkout validation, sales tax and itemized summary

- **AC-064** Given a cart at checkout, When checkout starts, Then availability (per location), dates, package status, prices, promotions and sales tax are revalidated on the server and any change is shown before payment. _(decisions: D-002, D-003)_
- **AC-065** Given a validated cart, When the order summary renders, Then it itemizes each package line by part, extra rooms and add-ons, subtotal, each discount (with a "cap applied" note when the cap binds), points applied, sales tax from the tax service, fees and the total due, in USD. (Q10, Q12) _(decisions: D-002, D-003)_
- **AC-066** Given a plan spanning several seasons or years, When checkout renders, Then the payment schedule and renewal terms are shown and must be accepted before payment. (Q5) _(decisions: D-002, D-003)_
- **AC-067** Given the tax service is unavailable or times out, When checkout is validated, Then checkout is blocked with a retry message, no estimated tax is used, and no order or hold beyond the validation window is created. (Q10, ASSUMPTION-007) _(decisions: D-002, D-003)_
- **AC-068** Given an address and a cart, When tax is requested, Then the tax-service request contains the service address and taxable line amounts and the response is stored in the order snapshot. (Q10) _(decisions: D-002, D-003, D-022)_

## US-022 Hosted payment, order finalization and package snapshot

- **AC-069** Given the customer pays on the provider hosted page, When the provider's signed webhook confirms payment, Then the order is finalized and a receipt with booking summary is emailed. _(decisions: D-003)_
- **AC-070** Given a payment fails or is abandoned, When the checkout session ends, Then no order is finalized and held capacity is released. _(decisions: D-003)_
- **AC-071** Given any checkout, When requests and logs are inspected, Then no card number or security code is received, stored or logged by the platform. _(decisions: D-003)_
- **AC-072** Given the pay-in-full option, When the webhook confirms payment, Then the order is CONFIRMED with schedule = one payment; given the installments option, Then it is CONFIRMED after the first installment and the provider's saved payment method is stored by token only. (Q4, Q5) _(decisions: D-003, D-012)_
- **AC-073** Given payment is confirmed for an order, When the order is finalized, Then each line stores an immutable snapshot of its package version: parts taken, tier, rooms and room types, exterior areas, every item with quantity and quality note, add-ons, unit prices, discounts and tax. (Q18, Q21) _(decisions: D-022, D-006)_
- **AC-074** Given a confirmed order, When an admin later edits the package items, quantities, prices, default rooms or extra-room price, or retires the package, Then the order, its receipt and its booking summary show the original snapshot unchanged. _(decisions: D-022, D-006)_

## US-023 Gift redemption by recipient

- **AC-075** Given a recipient opens a valid gift link, When they confirm a US service address inside a location's service area, choose the room types of the gifted package if it has an Interior part, and choose an available date of that location, Then a booking is created for the gift at that location. (Q18, Q20) _(decisions: D-009, D-013)_
- **AC-076** Given an invalid, expired or already redeemed gift link, When it is opened, Then an error is shown and no booking is created. _(decisions: D-009, D-013)_

## US-024 Order history, tracking, package snapshot and change/cancellation requests

- **AC-077** Given a signed-in customer with orders, When they open order history, Then each order shows its current service status and booking summary. _(decisions: D-014, D-013)_
- **AC-078** Given an order line for a package, When the customer opens order detail, Then it lists the snapshot contents: parts taken, tier, rooms and room types, exterior areas, items with quantities and add-ons, exactly as purchased. (Q21) _(decisions: D-022)_
- **AC-079** Given an order, When the customer submits a change or cancellation request, Then the request is created with status OPEN, the order is unchanged, the customer is told that staff will review it, and it appears in the queue of the order's location. (Q6) _(decisions: D-014, D-013)_

## US-025 Assistant chat: package recommendations, pricing and cart actions

- **AC-080** Given a customer describes wants in everyday language, When they message the assistant, Then it recommends published packages from the live catalog, explains what each part includes, and explains prices and eligible offers. _(decisions: D-004, D-020)_
- **AC-081** Given the customer directs a change, When the assistant adds or edits a package selection (part, room count, tier, add-ons), Then the cart changes only after that instruction and the change is visible in the cart. (Q18..Q21) _(decisions: D-004, D-002)_
- **AC-082** Given a package selection built or edited through the assistant, When it is priced, Then the assistant applies the same package, room and add-on rules and the same prices as the configurator, never inventing items or prices. _(decisions: D-004, D-002)_

## US-026 Assistant guardrails, Azure OpenAI adapter and staff handoff

- **AC-083** Given a cart prepared with the assistant, When the customer asks to buy, Then the assistant shows the final cart and links to secure checkout and never places the order itself. _(decisions: D-004)_
- **AC-084** Given a message containing card details, When the assistant receives it, Then it asks the customer not to share them, redacts them from stored history, and never requests card data. _(decisions: D-004)_
- **AC-085** Given a custom quote, a payment issue or an unresolved request, When the assistant cannot complete it, Then it hands off to staff (queue of the customer's location) with a conversation summary and informs the customer. _(decisions: D-004)_
- **AC-086** Given the assistant model call, When it is made, Then it goes through the `IChatModel` adapter to Azure OpenAI configuration, carries no card data or unnecessary PII (no email/phone/address), and tests substitute a recorded fake. (Q14) _(decisions: D-004)_

## US-027 Admin pricing, discount cap, tier points rates, gift terms and audit trail

- **AC-087** Given a Central Admin sets add-on and fee prices, discount eligibility, the discount cap, gift terms and tier points rates, When they save, Then the new version takes effect at its effective date. (Q11, Q12) _(decisions: D-006, D-016, D-007)_
- **AC-088** Given a confirmed order, When catalog, package or pricing changes are published later, Then the confirmed order's price and terms are unchanged. _(decisions: D-006, D-016, D-022)_
- **AC-089** Given a change to pricing, a package, a promotion or a refund, When it is saved, Then an audit entry records the actor, time and before and after values. _(decisions: D-006, D-016, D-015)_

## US-028 Location staff operations: capacity, bookings, specialty requests, refunds

- **AC-090** Given a Location Admin or Location Crew Manager sets capacity per service area and date for their location, When a booking would exceed capacity, Then it is blocked and the customer is offered other dates of that location. (Q3) _(decisions: D-008, D-013, D-015)_
- **AC-091** Given staff of a location update an order status or handle a specialty request for that location, When they save, Then the customer sees the new status in order tracking. _(decisions: D-008, D-013, D-015)_
- **AC-092** Given a Location Admin (own location) or Central Admin issues a refund, When it completes, Then the refund is recorded in the audit log and loyalty points are adjusted; refunds of sent gifts are refused (AC-093). (Q7, Q8; role set pending O-17) _(decisions: D-008, D-013, D-015, D-007)_
- **AC-093** Given a gift that has been sent, When any staff member attempts to refund it, Then the API returns 422 `GIFT_NON_REFUNDABLE` and no money moves; the refund UI explains why. (Q8) _(decisions: D-008, D-013, D-015, D-009)_
- **AC-094** Given a Location Crew Manager of a location, When they view bookings and orders, Then customer contact data is masked except what the service visit requires (name, address, phone, and the package item list for the visit). (ASSUMPTION-011) _(decisions: D-008, D-013, D-015, D-005)_

## US-029 Reporting: revenue and bookings by location, season and package

- **AC-095** Given bookings, orders, refunds and loyalty data exist, When staff open reports with a date range, Then they show revenue (net of refunds) and confirmed bookings by season and by location, plus discount usage, gift redemptions and loyalty activity as supporting tables; Location roles see only their location. (Q15) _(decisions: D-013)_
- **AC-096** Given the reporting dashboard, When a Central Admin opens it, Then headline measures are only revenue and bookings with per-location breakdown, and totals reconcile to orders and refunds. (Q15) _(decisions: D-013)_
- **AC-097** Given confirmed orders with package snapshots, When staff open the package report for a date range, Then revenue (net of refunds) and bookings are listed per package, per part (Interior, Exterior, both) and per tier, add-on revenue is shown separately, retired packages still appear, and totals reconcile to the headline revenue and bookings. (Q15, Q19) _(decisions: D-013, D-022)_

## US-030 Mobile-first responsive and accessible UI foundation

- **AC-098** Given viewport widths of 360, 768 and 1280 pixels, When key pages render, Then content is usable with no horizontal scrolling and the 360 layout is designed first (mobile-first). (Q17) _(decisions: D-010)_
- **AC-099** Given any form, When used by keyboard only, Then every field and action is reachable with visible focus, fields have labels and errors are announced to assistive technology. _(decisions: D-010, D-018)_
- **AC-100** Given any informational image, When rendered, Then it has meaningful alt text and decorative images are hidden from assistive technology. _(decisions: D-010)_
- **AC-101** Given the collections Fall, Spring, Christmas and Summer, When a package or collection page renders, Then the seasonal accent colors apply from shared design tokens while text and controls keep at least 4.5:1 contrast. (Q16) _(decisions: D-010)_

## US-031 Privacy: encryption, log hygiene, export and delete

- **AC-102** Given customer profile, address and preference data, When stored and transmitted, Then it is encrypted in transit and at rest and excluded from application logs. _(decisions: D-011)_
- **AC-103** Given a signed-in customer, When they request their data export or account deletion, Then the request is honored per policy and one customer can never read another customer's data. _(decisions: D-011)_

## US-032 Personalized home and full package browse

- **AC-104** Given a signed-in customer with stated interests, When the home page loads, Then it shows packages matching those interests, eligible loyalty offers and the current points balance. _(decisions: D-007, D-020)_
- **AC-105** Given any signed-in customer, When they choose browse full catalog, Then all published packages are available regardless of stated preferences. _(decisions: D-007, D-020)_

## US-033 Location staff management and change/cancellation request review

- **AC-106** Given a Location Admin, When they create or deactivate a Location Crew Manager for their location, Then it is saved and audited, and they cannot create a Central Admin or staff for another location. (Q9) _(decisions: D-014, D-013)_
- **AC-107** Given an OPEN change or cancellation request for an order of Location A, When a Location Admin of A (or a Central Admin) approves or denies it with a reason, Then the status becomes APPROVED/DENIED, the decision is audited, and the customer is emailed and sees the outcome; a Location B admin gets 403. (Q6) _(decisions: D-014, D-013)_
- **AC-108** Given an APPROVED cancellation request, When the decision is saved, Then no refund is created automatically and the order shows a "refund pending admin review" flag for admins with `refund.issue`. (Q6, Q7) _(decisions: D-014, D-013)_

## US-034 Pay in full or installments, opt-in auto-renew, failed-installment handling

- **AC-109** Given a cart eligible for installments, When checkout renders, Then the customer can choose "pay in full" or "installments", sees the total due now and the complete schedule for each option before paying. (Q5) _(decisions: D-012, D-003)_
- **AC-110** Given an installment plan over several seasons/years, When the schedule is generated, Then installment amounts (including tax) sum exactly to the order total, due dates fall before each service season, and rounding remainder goes to the first installment. _(decisions: D-012, D-003)_
- **AC-111** Given the customer ticks opt-in auto-renew (default unticked) with renewal terms displayed, When the order is confirmed, Then consent (timestamp, terms version) is stored; without the tick no renewal is created; the customer can revoke it before the next charge. (Q5, ASSUMPTION-010) _(decisions: D-012, D-003)_
- **AC-112** Given a scheduled installment charge fails, When the job runs, Then the installment becomes PAST_DUE, the customer is emailed, a staff queue item is created for the order's location, and the order is not auto-cancelled. (ASSUMPTION-009) _(decisions: D-012, D-003)_

