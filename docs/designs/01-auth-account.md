> **Superseded for visuals (rev. 3).** The clickable HTML prototype in [prototype/index.html](prototype/index.html) is the visual and flow source of truth (ADR-019). This document is kept as a written spec; where they differ, the prototype and screens.json win.

# Page design 01 — Authentication and account

Stories: US-002, US-004, US-005, US-014 (availability badge), US-028. UC-001, UC-002, UC-003, UC-023.

## P-01 Register / Sign in
```
+--------------------------------------+
| SPARK                                |
| [ Sign in | Create account ]  (tabs) |
| Email    [______________________]    |
| Password [______________________] (show)|
| [ Sign in ]    Forgot password?      |
| -- generic error: "Email or password is incorrect" --|
+--------------------------------------+
```
Create account: name, email, password (rules listed live), terms checkbox, `[Create account]` -> "Check your email to verify" screen.
States: submitting (button busy), throttled ("Too many attempts, try again in N minutes"), verify-pending, error. After sign in -> Home (P-02).
Responsive: single centred card at all widths (max 420 px). A11y: tabs are a proper tablist; password show/hide toggle has name and state; errors announced.

## P-02 Profile and contact
Fields: name, phone, marketing opt-in; `[Save]`; success toast. Sections nav: Profile | Homes | Preferences | Privacy.

## P-03 My homes
```
+ My homes ------------------------------------------ [ + Add home ] +
| Lake house   12 Elm St, Austin TX 78701   [Serviceable v] [Edit][Remove] |
| Condo        9 Pine Ave, Reno NV          [Not serviceable x] [Edit][Remove]|
+---------------------------------------------------------------------+
```
Add/Edit home form: label, address (US only: state dropdown, ZIP; country fixed "United States"), home type, size, rooms list, exterior areas list. After save, availability check runs and shows badge with **serving location name** and next bookable date, or restriction text. Remove asks for confirmation dialog; blocked with message if confirmed upcoming booking.
States: empty ("Add your first home to start planning"), loading, error. Mobile: cards stack, actions in overflow menu. A11y: badge has text not colour only.

## P-04 Preferences
Chips/checkboxes: room types, styles, colours (swatches with text names), free-text special requests; `[Save preferences]`; note "You can browse everything regardless of preferences."

## P-05 Privacy
`[Download my data]`, `[Request account deletion]` (confirm dialog explaining retention of order/tax records); status of requests.
