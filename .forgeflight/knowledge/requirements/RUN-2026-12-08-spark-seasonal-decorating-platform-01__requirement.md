# Seasonal Decorating Platform (SPARK) — High-Level Requirements (verbatim)

Goal: Let customers design, book, and pay for seasonal home decorating services for themselves or as gifts. Give the business one place to manage designs, prices, promotions, and orders. This defines what the platform should do, not how to build it.

## 1. Customer accounts and personalization
- Customers can register, sign in, and manage contact details, service addresses, home profiles, and decorating preferences (room types, favorite styles/colors, special requests).
- Customers can save/manage multiple homes. Platform checks service availability by address before checkout.
- After sign-in, show designs based on stated interests, eligible loyalty offers and current points balance. Customers can update preferences and browse the full catalog anytime.

## 2. Seasonal plans and design selection
- Four collections: Fall, Spring, Christmas, Summer. Book one season or combine any available seasons across one or more years.
- Choose interior only, exterior only, or both independently per home and season. Interiors: room types and number of rooms. Exteriors: areas such as entryway, porch, yard.
- Image galleries filtered by season, room type, exterior area, style. Each design shows inclusions, applicable service tiers, add-ons, restrictions. Mix and match eligible designs across spaces.
- Request specialty décor/accommodations. Flag requests needing a custom quote and show which costs are not yet confirmed before commit.

## 3. Pricing, discounts, and loyalty
- Configurable service tiers (e.g., Essential, Signature, Premium); show inclusions; price updates as scope, room count, exterior areas, designs, or add-ons change.
- First-time, multi-season, multi-year, multi-home discounts. Show each applied discount and savings before payment. Configurable eligibility, expiration, stacking rules applied consistently in cart and chatbot.
- Earn points on eligible completed orders, view balance/activity, redeem for eligible rewards/discounts. Show points earned/redeemed per order; adjust points on refund.

## 4. Gifts, cart, checkout
- Buy a package for friends/family, add gift message, send digitally. Recipient confirms service address and selects an available date. Show service-area restrictions before purchase.
- One cart with selections for different homes, seasons, years, gift recipients; add/edit/remove; grouped by home or recipient.
- Checkout validates availability, dates, pricing, promotions. Itemized total with taxes, fees, discounts, points. Multi-year plans: clear payment schedule and renewal terms before purchase.
- Secure payment provider. Finalize order only after payment confirmed; send receipt and booking summary. Customers view orders, track service status, request changes/cancellations under business policies.

## 5. Conversational AI assistant
- Customers describe wants in everyday language; assistant recommends designs/plans, explains prices and eligible offers, adds/edits cart selections at the customer's direction.
- Uses same catalog, pricing, availability, loyalty rules as storefront. Shows final cart for review and requires explicit customer confirmation via secure checkout before placing an order. Never ask for card details in chat. Hand off custom quotes, payment issues, unresolved requests to staff.

## 6. Admin and service operations
- Authorized staff configure seasonal dates and booking windows; publish/retire designs and images; manage room and exterior categories, packages, tiers, add-ons, service areas.
- Admins set prices, discount eligibility/stacking, gift terms, loyalty rules. Catalog/pricing updates must not silently change confirmed orders.
- Staff manage capacity, bookings, specialty requests, order status. Basic reporting: bookings by season, sales, discount usage, gift redemptions, loyalty activity.

## 7. Experience, security, privacy
- Responsive React web app for phones/tablets/desktops, accessible forms, keyboard navigation, meaningful image descriptions.
- Protect customer profiles, addresses, preferences. Separate customer and staff access, restrict sensitive actions by role, record changes to pricing, promotions, and refunds.

## Business decisions before launch (open decisions/assumptions)
Tier inclusions, prices and discount limits, points earning/redemption rates, service areas and booking capacity, policies for gifts, renewals, cancellations, refunds.
