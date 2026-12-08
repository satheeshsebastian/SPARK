# Designs

Open [prototype/index.html](prototype/index.html) for the end-to-end flow map and journeys (customer J-01..J-15, admin J-A1..J-A9). Each of the 55 screens is one HTML page in `prototype/`; `screens.json` lists SCR ids, personas, use cases, ACs, states and flow edges. Shared look: `tokens.css` (seasonal themes Fall/Spring/Christmas/Summer, mobile-first responsive) and `styles.css`; `proto.js` only toggles states. No CDN or external assets. Screenshots: `prototype/screenshots/`.

The numbered markdown files (00-09) are the earlier wireframes, retained as written specs and superseded for visuals.

| SCR | Title | Persona | Page |
|---|---|---|---|
| SCR-001 | Storefront (signed out) | visitor | [storefront.html](prototype/storefront.html) |
| SCR-002 | Create account | visitor | [register.html](prototype/register.html) |
| SCR-003 | Sign in | visitor | [signin.html](prototype/signin.html) |
| SCR-004 | Home (personalized) | customer | [home.html](prototype/home.html) |
| SCR-005 | Account: contact details | customer | [profile.html](prototype/profile.html) |
| SCR-006 | Account: homes | customer | [homes.html](prototype/homes.html) |
| SCR-007 | Account: decorating preferences | customer | [preferences.html](prototype/preferences.html) |
| SCR-008 | Service availability check | customer | [availability.html](prototype/availability.html) |
| SCR-009 | Design gallery | customer | [gallery.html](prototype/gallery.html) |
| SCR-010 | Design detail | customer | [designdetail.html](prototype/designdetail.html) |
| SCR-011 | Plan builder: seasons and scope | customer | [planbuilder.html](prototype/planbuilder.html) |
| SCR-012 | Plan builder: rooms and exterior areas | customer | [rooms.html](prototype/rooms.html) |
| SCR-013 | Specialty decor request | customer | [specialty.html](prototype/specialty.html) |
| SCR-014 | Service tiers and live price | customer | [tiers.html](prototype/tiers.html) |
| SCR-015 | Plan price and applied discounts | customer | [pricingsum.html](prototype/pricingsum.html) |
| SCR-016 | Cart | customer | [cart.html](prototype/cart.html) |
| SCR-017 | Buy a gift | customer | [gift.html](prototype/gift.html) |
| SCR-018 | Checkout: review and validation | customer | [checkout.html](prototype/checkout.html) |
| SCR-019 | Checkout: payment option, schedule and renewal terms | customer | [payoptions.html](prototype/payoptions.html) |
| SCR-020 | Hand-off to hosted payment page | customer | [hosted.html](prototype/hosted.html) |
| SCR-021 | Order confirmation and receipt | customer | [confirmation.html](prototype/confirmation.html) |
| SCR-022 | Payment failed or cancelled | customer | [payfail.html](prototype/payfail.html) |
| SCR-023 | Redeem a gift | recipient | [giftredeem.html](prototype/giftredeem.html) |
| SCR-024 | My orders | customer | [orders.html](prototype/orders.html) |
| SCR-025 | Order detail and tracking | customer | [orderdetail.html](prototype/orderdetail.html) |
| SCR-026 | Request a change or cancellation | customer | [changerequest.html](prototype/changerequest.html) |
| SCR-027 | Installments and auto-renew | customer | [installments.html](prototype/installments.html) |
| SCR-028 | Loyalty points | customer | [loyalty.html](prototype/loyalty.html) |
| SCR-029 | Chat assistant | customer | [assistant.html](prototype/assistant.html) |
| SCR-030 | Assistant: final cart review | customer | [assistcart.html](prototype/assistcart.html) |
| SCR-031 | Assistant: hand-off to staff | customer | [handoff.html](prototype/handoff.html) |
| SCR-032 | Privacy and data | customer | [privacy.html](prototype/privacy.html) |
| SCR-033 | Error and system pages | all | [errors.html](prototype/errors.html) |
| SCR-034 | Staff sign-in | staff | [staffsignin.html](prototype/staffsignin.html) |
| SCR-035 | Reports: revenue and bookings | central-admin | [reports.html](prototype/reports.html) |
| SCR-036 | System status | central-admin | [sysstatus.html](prototype/sysstatus.html) |
| SCR-037 | Bookings and orders | location-admin | [bookings.html](prototype/bookings.html) |
| SCR-038 | Order detail and refund | location-admin | [orderadmin.html](prototype/orderadmin.html) |
| SCR-039 | Specialty quote requests | location-admin | [specialtyq.html](prototype/specialtyq.html) |
| SCR-040 | Change and cancellation review | location-admin | [changereview.html](prototype/changereview.html) |
| SCR-041 | Assistant hand-off queue | location-admin | [handoffq.html](prototype/handoffq.html) |
| SCR-042 | Past-due installments | location-admin | [pastdueq.html](prototype/pastdueq.html) |
| SCR-043 | Locations | central-admin | [locations.html](prototype/locations.html) |
| SCR-044 | Capacity and service areas | location-admin | [capacity.html](prototype/capacity.html) |
| SCR-045 | Location staff | location-admin | [staffmgmt.html](prototype/staffmgmt.html) |
| SCR-046 | Seasons and booking windows | central-admin | [seasons.html](prototype/seasons.html) |
| SCR-047 | Designs (catalog) | central-admin | [designsadmin.html](prototype/designsadmin.html) |
| SCR-048 | Edit design | central-admin | [designedit.html](prototype/designedit.html) |
| SCR-049 | Tiers, categories and add-ons | central-admin | [tiersadmin.html](prototype/tiersadmin.html) |
| SCR-050 | Prices and gift terms | central-admin | [pricingadmin.html](prototype/pricingadmin.html) |
| SCR-051 | Discounts and stacking cap | central-admin | [discountsadmin.html](prototype/discountsadmin.html) |
| SCR-052 | Loyalty rules (tier points) | central-admin | [loyaltyadmin.html](prototype/loyaltyadmin.html) |
| SCR-053 | Audit log | central-admin | [audit.html](prototype/audit.html) |
| SCR-054 | Roles and permissions | central-admin | [roles.html](prototype/roles.html) |
| SCR-055 | Design system | all | [design-system.html](prototype/design-system.html) |
