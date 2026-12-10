# Lesson RUN-2026-12-08-spark-seasonal-packages-platform-01 L-15

- Stage: forge
- Source (verifiable): run.json findings, RUN-2026-12-08-spark-seasonal-packages-platform-01

Finding F-005 (blocker, resolved): [US-030] SCR-036 Errors/offline and SCR-062 Design system pages exist (src/web/src/pages/Errors.tsx, DesignSystem.tsx) but are never imported by any src/web/src/routes/*.tsx and are unreachable; App.tsx:49 catch-all redirects unknown URLs to the first route (/admin/status) instead of rendering the 404/forbidden/server error/offline states. Fix: add routes (e.g. /errors, /design-system) and render Errors kind=notfound for '*'. Resolution: routes/system.tsx adds /errors*, /design-system; catch-all renders Errors notfound; App.test.tsx
