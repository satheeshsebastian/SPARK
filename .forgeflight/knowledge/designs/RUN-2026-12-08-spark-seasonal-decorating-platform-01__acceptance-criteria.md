# Acceptance criteria — SPARK (REQ-001)

Single source for AC registration in the run record (`ac --req REQ-001`). Format: `| AC | Story | Level | Given / When / Then |`. Level = test pyramid level (unit / integration / component / e2e). Each AC belongs to exactly one story.

| AC | Story | Level | Given / When / Then |
|---|---|---|---|
| AC-001 | US-001 | integration | Given a fresh checkout, When install, build and test commands run, Then the API and web app build and the API health endpoint returns status ok. |
| AC-002 | US-002 | integration | Given a visitor submits a valid email and a compliant password, When they register, Then a customer account is created and a verification email is queued. |
| AC-003 | US-002 | e2e | Given a registered customer enters valid credentials, When they sign in, Then a session starts and they land on the personalized home page. |
| AC-004 | US-002 | integration | Given five consecutive failed sign-in attempts for one account, When a sixth attempt is made, Then it is throttled and the response shows a generic message that does not reveal whether the email exists. |
| AC-005 | US-003 | integration | Given a signed-in customer token, When it requests any staff endpoint, Then the API returns 403 and no staff data. |
| AC-006 | US-003 | integration | Given a staff user with the Support role, When they attempt a refund or a price change, Then the action is denied and the denial is logged. |
| AC-007 | US-004 | component | Given a signed-in customer edits contact details, When they save, Then the new values persist and display after reload. |
| AC-008 | US-004 | integration | Given a customer adds a home with address, home type and size, When they save, Then the home appears in the list and can be edited or removed. |
| AC-009 | US-004 | integration | Given a customer has several homes, When they select a home in any flow, Then only that home is used for the items being configured. |
| AC-010 | US-005 | component | Given a customer sets room types, favorite styles, colors and special requests, When they save, Then the preferences persist and can be updated at any time. |
| AC-011 | US-006 | integration | Given a home address inside a configured service area, When availability is checked, Then the home shows as serviceable with its next bookable date. |
| AC-012 | US-006 | integration | Given a home address outside every service area, When availability is checked, Then the customer sees a not-serviceable message before checkout and cannot check out items for that home. |
| AC-013 | US-007 | component | Given published designs, When the customer filters by season, room type, exterior area and style, Then only matching designs show with a result count. |
| AC-014 | US-007 | component | Given a customer opens a design, When the detail view loads, Then it lists inclusions, applicable service tiers, add-ons and restrictions, and every image has descriptive alt text. |
| AC-015 | US-007 | integration | Given several eligible designs, When the customer assigns different designs to different spaces, Then each assignment is kept and an ineligible design is rejected with its restriction reason. |
| AC-016 | US-008 | integration | Given the four collections Fall, Spring, Christmas and Summer, When the plan builder loads, Then only seasons inside an open booking window are selectable and closed seasons show their opening date. |
| AC-017 | US-008 | integration | Given a customer selects several seasons across one or more years, When they add them, Then each season and year becomes its own plan line. |
| AC-018 | US-008 | component | Given a home and a season, When the customer chooses interior, exterior or both, Then each scope is configured independently of the other. |
| AC-019 | US-009 | integration | Given interior scope is chosen, When the customer selects room types and room counts, Then the counts are stored on the plan line and included in the price. |
| AC-020 | US-009 | integration | Given exterior scope is chosen, When the customer selects areas such as entryway, porch and yard, Then the areas are stored on the plan line and included in the price. |
| AC-021 | US-010 | integration | Given a customer submits a specialty décor or accommodation request, When it is saved, Then the line is flagged as requiring a custom quote and the request is attached to it. |
| AC-022 | US-010 | component | Given a cart line has unconfirmed costs, When the cart or checkout renders, Then those costs are labelled to be quoted, are excluded from the payable total, and the customer must acknowledge before committing. |
| AC-023 | US-011 | component | Given tiers such as Essential, Signature and Premium are configured, When the customer views them, Then each tier lists its inclusions. |
| AC-024 | US-011 | unit | Given a configured plan, When scope, room count, exterior areas, designs, tier or add-ons change, Then the itemized price is recalculated and displayed with the new total. |
| AC-025 | US-012 | unit | Given first-time, multi-season, multi-year and multi-home discount rules, When a cart qualifies, Then each applied discount is shown by name with its savings amount before payment. |
| AC-026 | US-012 | unit | Given eligibility, expiration and stacking rules, When a cart is priced, Then only eligible unexpired discounts apply and stacking resolves by the configured priority. |
| AC-027 | US-012 | integration | Given the same cart, When it is priced through the storefront and through the assistant, Then the totals and applied discounts are identical. |
| AC-028 | US-013 | integration | Given an eligible order whose service is marked complete, When completion is recorded, Then points computed from the configured rate are credited to the loyalty ledger and shown on that order. |
| AC-029 | US-013 | integration | Given a customer with enough points, When they redeem points for an eligible reward or discount, Then the balance decreases and the points redeemed are shown on the order. |
| AC-030 | US-013 | integration | Given an order with points earned or redeemed, When a refund is processed, Then earned points are reversed and redeemed points are restored in the ledger. |
| AC-031 | US-013 | component | Given a signed-in customer, When they open loyalty, Then the current balance and dated activity history are shown. |
| AC-032 | US-014 | integration | Given a signed-in customer with stated interests, When the home page loads, Then it shows designs matching those interests, eligible loyalty offers and the current points balance. |
| AC-033 | US-014 | component | Given any signed-in customer, When they choose browse full catalog, Then all published designs are available regardless of stated preferences. |
| AC-034 | US-015 | integration | Given one cart, When the customer adds selections for different homes, seasons, years and gift recipients, Then all are kept in the same cart. |
| AC-035 | US-015 | component | Given a cart with mixed items, When the customer switches the grouping, Then lines are grouped by home or by recipient with subtotals. |
| AC-036 | US-015 | component | Given cart lines, When the customer adds, edits or removes a line, Then the cart totals and applied discounts update immediately. |
| AC-037 | US-016 | integration | Given a gift package, When the purchaser enters recipient email, a gift message and a send date and pays, Then the gift is stored and the digital gift is sent on the send date. |
| AC-038 | US-016 | component | Given service-area restrictions exist, When the purchaser starts a gift purchase, Then the restrictions are shown before any payment. |
| AC-039 | US-017 | integration | Given a cart at checkout, When checkout starts, Then availability, dates, prices and promotions are revalidated on the server and any change is shown before payment. |
| AC-040 | US-017 | component | Given a validated cart, When the order summary renders, Then it itemizes subtotal, taxes, fees, each discount and points applied, and the total due. |
| AC-041 | US-017 | component | Given a multi-year plan in the cart, When checkout renders, Then the payment schedule and renewal terms are shown and must be accepted before payment. |
| AC-042 | US-018 | integration | Given the customer pays on the provider hosted page, When the provider's signed webhook confirms payment, Then the order is finalized and a receipt with booking summary is emailed. |
| AC-043 | US-018 | integration | Given a payment fails or is abandoned, When the checkout session ends, Then no order is finalized and held capacity is released. |
| AC-044 | US-018 | integration | Given any checkout, When requests and logs are inspected, Then no card number or security code is received, stored or logged by the platform. |
| AC-045 | US-019 | integration | Given a recipient opens a valid gift link, When they confirm a service address inside the service area and choose an available date, Then a booking is created for the gift. |
| AC-046 | US-019 | integration | Given an invalid, expired or already redeemed gift link, When it is opened, Then an error is shown and no booking is created. |
| AC-047 | US-020 | component | Given a signed-in customer with orders, When they open order history, Then each order shows its current service status and booking summary. |
| AC-048 | US-020 | integration | Given an order, When the customer requests a change or cancellation, Then the business policy outcome is shown and the request appears in the staff queue. |
| AC-049 | US-021 | integration | Given a customer describes wants in everyday language, When they message the assistant, Then it replies with designs and plans from the live catalog and explains prices and eligible offers. |
| AC-050 | US-021 | integration | Given the customer directs a change, When the assistant adds or edits a cart selection, Then the cart changes only after that instruction and the change is visible in the cart. |
| AC-051 | US-022 | integration | Given a cart prepared with the assistant, When the customer asks to buy, Then the assistant shows the final cart and links to secure checkout and never places the order itself. |
| AC-052 | US-022 | integration | Given a message containing card details, When the assistant receives it, Then it asks the customer not to share them, redacts them from stored history, and never requests card data. |
| AC-053 | US-022 | integration | Given a custom quote, a payment issue or an unresolved request, When the assistant cannot complete it, Then it hands off to staff with a conversation summary and informs the customer. |
| AC-054 | US-023 | integration | Given an authorized staff member, When they set season dates and booking windows, Then storefront season availability reflects the windows. |
| AC-055 | US-023 | integration | Given an authorized staff member, When they publish or retire a design, Then it appears or disappears in the catalog and publishing is refused without image alt text. |
| AC-056 | US-023 | integration | Given an authorized staff member, When they manage categories, packages, tiers, add-ons and service areas, Then the changes are saved and used by new quotes. |
| AC-057 | US-024 | integration | Given an admin sets prices, discount eligibility and stacking, gift terms and loyalty rules, When they save, Then the new version takes effect at its effective date. |
| AC-058 | US-024 | integration | Given a confirmed order, When catalog or pricing changes are published later, Then the confirmed order's price and terms are unchanged. |
| AC-059 | US-024 | integration | Given a change to pricing, a promotion or a refund, When it is saved, Then an audit entry records the actor, time and before and after values. |
| AC-060 | US-025 | integration | Given staff set capacity per service area and date, When a booking would exceed capacity, Then it is blocked and the customer is offered other dates. |
| AC-061 | US-025 | integration | Given staff update an order status or handle a specialty request, When they save, Then the customer sees the new status in order tracking. |
| AC-062 | US-025 | integration | Given an authorized staff member issues a refund, When it completes, Then the refund is recorded in the audit log and loyalty points are adjusted. |
| AC-063 | US-026 | integration | Given bookings, orders and loyalty data exist, When staff open reports with a date range, Then they show bookings by season, sales, discount usage, gift redemptions and loyalty activity. |
| AC-064 | US-027 | e2e | Given viewport widths of 360, 768 and 1280 pixels, When key pages render, Then content is usable with no horizontal scrolling. |
| AC-065 | US-027 | component | Given any form, When used by keyboard only, Then every field and action is reachable with visible focus, fields have labels and errors are announced to assistive technology. |
| AC-066 | US-027 | component | Given any informational image, When rendered, Then it has meaningful alt text and decorative images are hidden from assistive technology. |
| AC-067 | US-028 | integration | Given customer profile, address and preference data, When stored and transmitted, Then it is encrypted in transit and at rest and excluded from application logs. |
| AC-068 | US-028 | integration | Given a signed-in customer, When they request their data export or account deletion, Then the request is honored per policy and one customer can never read another customer's data. |
