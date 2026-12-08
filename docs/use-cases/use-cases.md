# Use cases (rev. 2)

(rev) = changed after the BMAD dialogue; (new) = added.

| UC | Title | Actor | Epic | Main flow |
|---|---|---|---|---|
| UC-001 | Register and sign in | Customer | EP-001 | Register, verify email, sign in; throttle abuse |
| UC-002 | Manage profile, homes and preferences | Customer | EP-001 | Edit contact; add/edit/remove US homes; set preferences |
| UC-003 (rev) | Check service availability for a home | Customer | EP-001 | Enter home address; system routes it to the serving location; see serviceable or not; next bookable date |
| UC-004 | Get personalized home and browse catalog | Customer | EP-001 | Sign in; see picks, offers, points; browse everything |
| UC-005 | Build a seasonal plan for a home | Customer | EP-002 | Pick home, seasons/years, interior/exterior/both, rooms and areas |
| UC-006 | Explore and select designs | Customer | EP-002 | Filter gallery; open design; assign designs to spaces |
| UC-007 | Request specialty decor | Customer | EP-002 | Describe request; flagged for custom quote; see unconfirmed costs |
| UC-008 (rev) | Price a plan and apply discounts | Customer | EP-003 | Choose tier/add-ons; live price; all eligible discounts stack up to the cap; see each discount and savings |
| UC-009 (rev) | Earn, view and redeem loyalty points | Customer | EP-003 | Earn tier-based points on completion; view ledger; redeem; reversal on refund |
| UC-010 | Manage cart | Customer | EP-004 | Add/edit/remove lines; group by home or recipient |
| UC-011 (rev) | Buy a gift package | Purchaser | EP-004 | Choose package; recipient and message; see restrictions and non-refundable terms; accept; pay; digital send |
| UC-012 | Redeem a gift | Recipient | EP-004 | Open link; confirm address; pick date of the serving location; booking created |
| UC-013 (rev) | Check out and pay | Customer | EP-004 | Revalidate incl. sales tax; itemized total; pay on provider hosted page; receipt |
| UC-014 (rev) | Track orders and request changes | Customer | EP-005 | View orders/status; submit change or cancellation request (staff-reviewed); see decision |
| UC-015 | Plan with the AI assistant (Azure OpenAI) | Customer | EP-006 | Chat; recommendations and price explanations; cart edits; go to checkout |
| UC-016 | Hand off to staff | Customer / Staff | EP-006 | Assistant cannot resolve; handoff with summary to the customer's location queue |
| UC-017 | Configure catalog and seasons | Central Admin / staff | EP-007 | Season dates, windows; publish/retire designs; categories, tiers, add-ons |
| UC-018 (rev) | Configure pricing, discounts (cap), tier points, gift terms | Central Admin | EP-007 | Effective-dated edits; audit; confirmed orders unchanged |
| UC-019 (rev) | Manage capacity, bookings, orders and refunds | Location Crew Manager / Location Admin / Central Admin | EP-007 | Location-scoped capacity, specialty requests, status; admin-only refund; gifts sent are non-refundable |
| UC-020 (rev) | View reports | Staff | EP-007 | Revenue and bookings by location/season/range; supporting tables |
| UC-021 (rev) | Enforce role- and location-based access | Customer / Staff | EP-008 | Separate realms; three staff roles; location scope; denials logged |
| UC-022 | Use the site accessibly on any device | Customer | EP-008 | Responsive; keyboard; screen reader |
| UC-023 | Protect and manage personal data | Customer | EP-008 | Encrypt; no PII in logs; export; delete |
| UC-024 (rev) | Bootstrap platform | Developer | EP-008 | Install, build, test (.NET + React), health check with SQL Server, CI |
| UC-025 (new) | Manage locations, service areas and capacity | Central Admin | EP-009 | Create/edit/deactivate location; assign postal codes (no overlap); default capacity; time zone |
| UC-026 (new) | Manage location staff | Location Admin / Central Admin | EP-009 | Create/deactivate Location Crew Managers (and Location Admins by Central Admin); assignments audited |
| UC-027 (new) | Review change and cancellation requests | Location Admin / Central Admin | EP-005 | Open queue for the location; approve/deny with reason; customer notified; refund is a separate admin action |
| UC-028 (new) | Choose payment option, installments and auto-renew | Customer | EP-004 | At checkout pick pay-in-full or installments; see schedule; optionally opt in to auto-renew; installment failure handling |
