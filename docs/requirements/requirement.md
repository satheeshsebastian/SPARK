# Seasonal Decorating Platform (SPARK) — High-Level Requirements (clarified: seasonal packages)

Revision: clarified after the BMAD dialogue (BMAD-Q18..Q21). Sections 2 and 3 are re-centred on SEASONAL PACKAGES; everything else is the original requirement text, with the rev. 2 decisions (BMAD-Q1..Q17) unchanged.

Goal: Let customers choose, book, and pay for seasonal home decorating packages for themselves or as gifts. Give the business one place to manage packages, catalog items, prices, promotions, and orders. This defines what the platform should do, not how to build it.

## 1. Customer accounts and personalization
- Customers can register, sign in, and manage contact details, service addresses, home profiles, and decorating preferences (room types, favorite styles/colors, special requests).
- Customers can save/manage multiple homes. Platform checks service availability by address before checkout.
- After sign-in, show packages based on stated interests, eligible loyalty offers and current points balance. Customers can update preferences and browse the full catalog anytime.

## 2. Seasonal packages and package selection (CLARIFIED)
- The business sells predefined SEASONAL PACKAGES in four collections: Fall, Spring, Christmas, Summer (for example "Fall Cozy Home"). A package is a bundle of catalog ITEMS (wreath, garland, lights, centerpiece, ...) with quantities. Book one season or combine any available seasons across one or more years, for one or more homes.
- Every package has an INTERIOR part and an EXTERIOR part, each with its own included items and its own price.
  - Interior: includes N rooms by default (for example 3). The customer chooses the room types. Extra rooms are priced per additional room.
  - Exterior: made of areas such as entryway, porch and yard, each with included items.
  - The customer takes interior only, exterior only, or both, independently per home and season; each part is priced separately.
- Service tiers (Essential / Signature / Premium) change item quantity and quality inside the package. Add-ons are optional extra catalog items priced separately.
- Image galleries filtered by season, room type, exterior area, style show what each package includes (parts, items and quantities per tier), applicable tiers, add-ons and restrictions.
- Request specialty décor/accommodations. Flag requests needing a custom quote and show which costs are not yet confirmed before commit.

## 3. Pricing, discounts, and loyalty
- Configurable service tiers; show inclusions; the price updates as package, part, room count, tier or add-ons change: price = Interior part (default rooms + extra rooms) + Exterior part + add-ons, per tier.
- First-time, multi-season, multi-year, multi-home discounts. Show each applied discount and savings before payment. Configurable eligibility, expiration, stacking rules (all eligible stack up to a cap) applied consistently in cart and chatbot.
- Earn points (tier-based) on eligible completed orders, view balance/activity, redeem for eligible rewards/discounts. Show points earned/redeemed per order; adjust points on refund.

## 4. Gifts, cart, checkout
- Buy a package for friends/family, add gift message, send digitally. Recipient confirms service address and selects an available date. Show service-area restrictions before purchase. Gifts are non-refundable once sent.
- One cart with package selections for different homes, seasons, years, gift recipients; add/edit/remove; grouped by home or recipient.
- Checkout validates availability, dates, pricing, promotions. Itemized total with sales tax (tax service), fees, discounts, points. Pay in full or installments with opt-in auto-renew; clear payment schedule and renewal terms before purchase.
- Hosted payment provider. Finalize order only after payment confirmed; send receipt and booking summary. Customers view orders, track service status, request changes/cancellations (staff-reviewed). A confirmed order keeps a SNAPSHOT of the package contents and prices; later catalog changes never alter it.

## 5. Conversational AI assistant
- Customers describe wants in everyday language; assistant recommends packages, explains prices and eligible offers, adds/edits package selections (part, rooms, tier, add-ons) at the customer's direction.
- Uses the same catalog, package, pricing, availability, loyalty rules as storefront. Shows final cart for review and requires explicit customer confirmation via secure checkout before placing an order. Never ask for card details in chat. Hand off custom quotes, payment issues, unresolved requests to staff.

## 6. Admin and service operations
- Authorized staff configure seasonal dates and booking windows; manage the item catalog and the PACKAGES (items and quantities per part and tier, interior default room count, extra-room price, exterior areas, tiers, add-ons, seasonal windows, publish/retire) and service areas.
- Admins set prices, discount eligibility/stacking, gift terms, loyalty rules. Catalog/package/pricing updates must not silently change confirmed orders.
- Staff manage locations, crews, capacity, bookings, specialty requests, order status. Basic reporting: revenue and bookings by season, location and PACKAGE; discount usage, gift redemptions, loyalty activity as supporting tables.

## 7. Experience, security, privacy
- Mobile-first, fully responsive React web app (phones/tablets/desktops), accessible forms, keyboard navigation, meaningful image descriptions; warm, festive, premium look with seasonal accents.
- Protect customer profiles, addresses, preferences. Separate customer and staff access (roles Location Crew Manager, Location Admin, Central Admin), restrict sensitive actions by role, record changes to pricing, promotions, packages and refunds.

## Business decisions before launch (open decisions/assumptions)
Package contents and prices (placeholders until the business supplies them), tier inclusions, discount limits, points rates, service areas and booking capacity, policies for gifts, renewals, cancellations, refunds.
