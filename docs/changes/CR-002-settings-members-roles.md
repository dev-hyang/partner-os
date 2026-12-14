# CR-002: Settings area, members and role-based UI

| | |
|---|---|
| Status | Accepted |
| Raised | 2026-12-13 by the lead |
| Decided | 2026-12-13 |
| Slice | S1 |

## Why
The design has many configurable parts: sources, schedules, agents, policy, taxonomy and catalog. Baseline v0.1 had nowhere for a user to configure them, and it assumed a single user. The lead wants to invite members with different rights, and wants controls a user may not use to be visibly disabled.

## Change
- One Settings area with 11 tabs, each showing the minimum role allowed to edit it.
- Four roles: Owner, Maintainer, Member, Viewer.
- Disabled-with-reason controls; the server enforces the same check, and a denied call returns 403 and is audited.
- Settings can only narrow the policy ceiling defined in code.
- Settings are versioned, and an earlier version can be restored.
- Sources store a credential *reference*, never the secret.
- The non-goal "no multi-user" changes to "one workspace with members".

## Impact
| Area | Impact |
|---|---|
| PRD sections | S1 §5.6 (new), US-9, US-10, data model (`Member`, `SourceConfig`, `AgentConfig`, `SettingsVersion`), milestones |
| ADRs | New ADR-0010 |
| Schedule | S1 grows from 3–4 to 5 weeks (settings tabs in weeks 4–5) |
| Work already done | None affected |

## Decision
Accepted.

## Implementation
Design: commit b4ad553. Code: not started.
