# Lesson RUN-2026-12-08-spark-seasonal-packages-platform-01 L-16

- Stage: forge
- Source (verifiable): run.json findings, RUN-2026-12-08-spark-seasonal-packages-platform-01

Finding F-006 (blocker, resolved): [US-030] Customer pages render inside the STAFF shell: App.tsx:20-36 hard-codes a 'SPARK staff' header plus staff side-nav for every route, and CustomerLayout/SiteHeader (components/SiteHeader.tsx:36,83) is never used. All customer screens (SCR-001..035) lack the prototype site header, main nav, season/cart tools and footer, show staff navigation to customers, and '/' falls through to /admin/status. Fix: layout routes - CustomerLayout for customer paths, staff shell only for /admin and /staff. Resolution: fixed in commit after Lens: App.tsx customer/staff shells, SiteHeader nav links, Confirmation test poll interval; App.test.tsx + full suite pass
