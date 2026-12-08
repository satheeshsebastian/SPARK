# Use cases

## UC-001 Register and sign in
- Epic: EP-001
- Actor: Customer
- Steps: Register, verify email, sign in; throttle abuse
- Stories: US-002
- Screens: SCR-002, SCR-003

## UC-002 Manage profile, homes and preferences
- Epic: EP-001
- Actor: Customer
- Steps: Edit contact; add/edit/remove US homes; set preferences
- Stories: US-004, US-005
- Screens: SCR-005, SCR-006, SCR-007

## UC-003 Check service availability for a home
- Epic: EP-001
- Actor: Customer
- Steps: Enter home address; system routes it to the serving location; see serviceable or not; next bookable date
- Stories: US-018
- Screens: SCR-008

## UC-004 Get personalized home and browse packages
- Epic: EP-001
- Actor: Customer
- Steps: Sign in; see package picks, offers, points; browse everything
- Stories: US-032
- Screens: SCR-001, SCR-004

## UC-005 Build a seasonal plan for a home
- Epic: EP-002
- Actor: Customer
- Steps: Pick home, seasons/years and one package per season
- Stories: US-012
- Screens: SCR-012

## UC-006 Explore packages and the gallery
- Epic: EP-002
- Actor: Customer
- Steps: Browse collections; filter gallery; open package; see interior/exterior items per tier
- Stories: US-011
- Screens: SCR-009, SCR-010, SCR-011

## UC-007 Request specialty decor
- Epic: EP-002
- Actor: Customer
- Steps: Describe request; flagged for custom quote; see unconfirmed costs
- Stories: US-015
- Screens: SCR-017

## UC-008 Choose tier and add-ons and price the plan
- Epic: EP-003
- Actor: Customer
- Steps: Choose tier/add-ons; live price; all eligible discounts stack up to the cap; see each discount and savings
- Stories: US-014, US-016
- Screens: SCR-015, SCR-016, SCR-018

## UC-009 Earn, view and redeem loyalty points
- Epic: EP-003
- Actor: Customer
- Steps: Earn tier-based points on completion; view ledger; redeem; reversal on refund
- Stories: US-017
- Screens: SCR-031

## UC-010 Manage cart
- Epic: EP-004
- Actor: Customer
- Steps: Add/edit/remove package lines; group by home or recipient
- Stories: US-019
- Screens: SCR-019

## UC-011 Gift a package
- Epic: EP-004
- Actor: Purchaser
- Steps: Choose package, part, tier, rooms; recipient and message; see restrictions and non-refundable terms; accept; pay; digital send
- Stories: US-020
- Screens: SCR-020

## UC-012 Redeem a gift
- Epic: EP-004
- Actor: Recipient
- Steps: Open link; confirm address; choose room types; pick date of the serving location; booking created
- Stories: US-023
- Screens: SCR-026

## UC-013 Check out and pay
- Epic: EP-004
- Actor: Customer
- Steps: Revalidate incl. sales tax; itemized total; pay on provider hosted page; receipt; package snapshot stored
- Stories: US-021, US-022
- Screens: SCR-021, SCR-023, SCR-024, SCR-025

## UC-014 Track orders and request changes
- Epic: EP-005
- Actor: Customer
- Steps: View orders/status and package snapshot; submit change or cancellation request (staff-reviewed); see decision
- Stories: US-024
- Screens: SCR-027, SCR-028, SCR-029

## UC-015 Plan with the AI assistant (Azure OpenAI)
- Epic: EP-006
- Actor: Customer
- Steps: Chat; package recommendations and price explanations; cart edits; go to checkout
- Stories: US-025, US-026
- Screens: SCR-032, SCR-033, SCR-034, SCR-045

## UC-016 Hand off to staff
- Epic: EP-006
- Actor: Customer / Staff
- Steps: Assistant cannot resolve; handoff with summary to the customer's location queue
- Stories: US-026
- Screens: SCR-033, SCR-034, SCR-045

## UC-017 Configure seasons and booking windows
- Epic: EP-007
- Actor: Central Admin
- Steps: Season dates and windows per collection
- Stories: US-010
- Screens: SCR-050

## UC-018 Configure pricing, discounts (cap), tier points, gift terms
- Epic: EP-007
- Actor: Central Admin
- Steps: Effective-dated edits; audit; confirmed orders unchanged
- Stories: US-027
- Screens: SCR-057, SCR-058, SCR-059, SCR-060

## UC-019 Manage capacity, bookings, orders and refunds
- Epic: EP-007
- Actor: Location Crew Manager / Location Admin / Central Admin
- Steps: Location-scoped capacity, specialty requests, status; admin-only refund; gifts sent are non-refundable
- Stories: US-028
- Screens: SCR-041, SCR-042, SCR-043, SCR-048

## UC-020 View reports
- Epic: EP-007
- Actor: Staff
- Steps: Revenue and bookings by location/season/range; supporting tables
- Stories: US-029
- Screens: SCR-038, SCR-039

## UC-021 Enforce role- and location-based access
- Epic: EP-008
- Actor: Customer / Staff
- Steps: Separate realms; three staff roles; location scope; denials logged
- Stories: US-003
- Screens: SCR-037, SCR-061

## UC-022 Use the site accessibly on any device
- Epic: EP-008
- Actor: Customer
- Steps: Mobile-first; responsive; keyboard; screen reader; seasonal accents
- Stories: US-030
- Screens: SCR-036, SCR-062

## UC-023 Protect and manage personal data
- Epic: EP-008
- Actor: Customer
- Steps: Encrypt; no PII in logs; export; delete
- Stories: US-031
- Screens: SCR-035

## UC-024 Bootstrap platform
- Epic: EP-008
- Actor: Developer
- Steps: Install, build, test (.NET + React), health check with SQL Server, CI
- Stories: US-001
- Screens: SCR-040

## UC-025 Manage locations, service areas and capacity
- Epic: EP-009
- Actor: Central Admin
- Steps: Create/edit/deactivate location; assign postal codes (no overlap); default capacity; time zone
- Stories: US-006
- Screens: SCR-047

## UC-026 Manage location staff
- Epic: EP-009
- Actor: Location Admin / Central Admin
- Steps: Create/deactivate Location Crew Managers (and Location Admins by Central Admin); assignments audited
- Stories: US-033
- Screens: SCR-049, SCR-044

## UC-027 Review change and cancellation requests
- Epic: EP-005
- Actor: Location Admin / Central Admin
- Steps: Open queue for the location; approve/deny with reason; customer notified; refund is a separate admin action
- Stories: US-033
- Screens: SCR-049, SCR-044

## UC-028 Choose payment option, installments and auto-renew
- Epic: EP-004
- Actor: Customer
- Steps: At checkout pick pay-in-full or installments; see schedule; optionally opt in to auto-renew; installment failure handling
- Stories: US-034
- Screens: SCR-022, SCR-030, SCR-046

## UC-029 Configure a package
- Epic: EP-002
- Actor: Customer
- Steps: Choose interior, exterior or both; room count and room types; exterior areas; see extra-room pricing
- Stories: US-013
- Screens: SCR-013, SCR-014

## UC-030 Manage catalog items
- Epic: EP-010
- Actor: Central Admin
- Steps: Create/edit/retire items (wreath, garland, lights, centerpiece) with alt text
- Stories: US-007
- Screens: SCR-051, SCR-052

## UC-031 Manage packages
- Epic: EP-010
- Actor: Central Admin
- Steps: Define parts, items and quantities per tier, default rooms, extra-room price, exterior areas, windows; publish and retire
- Stories: US-009
- Screens: SCR-053, SCR-054

## UC-032 Manage tiers, room types and add-ons
- Epic: EP-010
- Actor: Central Admin
- Steps: Configure tiers, room types/area categories and add-on items and prices
- Stories: US-008
- Screens: SCR-055, SCR-056

## UC-033 View reports by package
- Epic: EP-007
- Actor: Staff
- Steps: Revenue and bookings per package, part and tier; add-on revenue
- Stories: US-029
- Screens: SCR-038, SCR-039

