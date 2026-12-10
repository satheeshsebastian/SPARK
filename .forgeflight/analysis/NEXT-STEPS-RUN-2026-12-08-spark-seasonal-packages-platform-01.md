# NEXT STEPS RUN-2026-12-08-spark-seasonal-packages-platform-01

Score 100/100 (verifier-based). Episodes recorded: 1/5 for baseline.

## Candidate policy changes (one atomic change at a time; simulate before activate)
- [collecting baseline (visits 1/3, episodes 1/5)] forge: Add an exit-checklist item to forge addressing: Lens blockers F-005 (Errors/DesignSystem screens unrouted, 404 redirects to /admin/status) and F-006 (customer pages render in staff shell); screens fidelity failed on 37/62 (evidence: rework 1 in RUN-2026-12-08-spark-seasonal-packages-platform-01)

Simulate: `node .github/scripts/forgeflight.mjs ril simulate --stage <s> --change "<text>"`; activation needs a positive simulation and `--approved-by <human>`.
