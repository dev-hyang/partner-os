# Change requests (CR)

A CR records a change to **requirements or scope** after a PRD baseline: why, what changes, impact, decision. ADRs record *how* we build; CRs record *what* we build changed and when.

## Process

1. **Raise.** Anyone (the lead, or a build session) copies `0000-template.md` to `CR-NNN-short-name.md` with Status `Proposed`. A build session that finds a requirement gap **does not edit the PRD**; it writes the CR, records it in `STATUS.md` under Blocked or Open CRs, and continues with work the CR does not affect.
2. **Decide** in the requirements session: `Accepted` or `Rejected`, with the date and the reason.
3. **Apply.** On acceptance, update the PRD (bump its version and list the CR in its Status line), write or update ADRs if the *how* changes, and add the work to `STATUS.md`.
4. **Close.** When the work ships, set Status `Implemented` with the commit.

Status flow: Proposed → Accepted → Implemented, or Proposed → Rejected. A CR is never deleted.

## Index

| CR | Title | Slice | Status | Decided | PRD / ADR |
|---|---|---|---|---|---|
| [CR-001](CR-001-scan-schedules-run-log.md) | Scan schedules, manual scan and per-run audit log | S1 | Implemented (0cb8c37) | 2026-12-13 | PRD S1 v0.2 · ADR-0009 |
| [CR-002](CR-002-settings-members-roles.md) | Settings area, members and role-based UI | S1 | Accepted | 2026-12-13 | PRD S1 v0.3 · ADR-0010 |
| [CR-003](CR-003-demo-work-instances.md) | Separate demo and work instances; work data stays on the laptop | All | Implemented (ff2b7f1) | 2026-12-14 | ADR-0011 |
| [CR-004](CR-004-legacy-notion-migration.md) | Migration path from the legacy `/partner` Notion queue | S1 | Accepted (plan) | 2026-12-13 | docs/migration |
| [CR-005](CR-005-s4-cadence-reports.md) | Team cadence and release review; slice order S1 → S4a → S2 → S3 → S4b | S4 | Accepted | 2026-12-14 | PRD S4 v0.1 · ADR-0012 |
| [CR-006](CR-006-prd-s1-out-of-scope-roles.md) | PRD S1 §5.7 still lists multi-user roles and notifications as out of scope | S1 | Implemented | 2026-12-14 | PRD S1 v0.4 §5.7 |
| [CR-007](CR-007-dedupe-metric-pairwise-f1.md) | Gate dedupe on pairwise F1, not pairwise accuracy (accuracy passes with dedupe switched off) | S1 | Implemented (c74cc85) | 2026-12-14 | PRD S1 v0.5 §4 · ADR-0007 §4 |
| [CR-008](CR-008-needs-human-from-measured-signals.md) | Decide "unsure" (US-2) from measured signals: the model never reports confidence below 0.85, so the 0.6 rule never fires | S1 | Implemented (9cb0341) | 2026-12-16 | PRD S1 v0.6 US-2, §4 |
| [CR-009](CR-009-recalibrate-needs-human-targets.md) | Recalibrate needs_human routing targets: rate relative to the gold share; scoped two-call trial for the missed kinds | S1 | Implemented (052f017) | 2026-12-16 | PRD S1 v0.7 §4 |
| [CR-010](CR-010-s1-settings-tab-scope.md) | What the Members, Sources, Agents and Policy tabs do in S1; source switch at Maintainer | S1 | Implemented (235e763) | 2026-12-23 | PRD S1 v0.8 §5.6 |
| [CR-011](CR-011-s1-remaining-settings-tabs.md) | What the Classification, Catalog, Notifications, Evaluation and Audit tabs do in S1 | S1 | Implemented (a4deea0) | 2026-12-23 | PRD S1 v0.9 §5.6 |
| [CR-012](CR-012-work-pilot-real-sources.md) | Work pilot with all four real sources; gateway approved; connector bridge first; the app reads `ai.json` | S1 | Accepted | 2026-12-24 | ADR-0022 |
| [CR-013](CR-013-urgency-from-deadlines-and-sprint-calendar.md) | Urgency from deadlines, impact and the sprint calendar; learned from pilot samples first | S1 | Accepted (values after the pilot review) | 2026-12-24 | PRD S1 §5.2, §5.6 |
