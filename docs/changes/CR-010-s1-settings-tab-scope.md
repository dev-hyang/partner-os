# CR-010: What the Members, Sources, Agents and Policy tabs do in S1

| | |
|---|---|
| Status | Implemented |
| Raised | 2026-12-23 by the S1 build session (week 4 Blocked rows in STATUS) |
| Decided | 2026-12-23, lead |
| Slice | S1 |

## Why

PRD §5.6 lists what each Settings tab configures. Four tabs depend on something S1 does not have:

| Tab | What is missing in S1 |
|---|---|
| Members & roles | Sign-in is a single local account (ADR-0019), so an invited member could not sign in. Multi-user is ADR-0021 option 3, still pending. |
| Sources | Sources are instance configuration read at start-up. Editing connections in the app needs rules for credential references, validation and restarts that no ADR covers yet. |
| Agents | "Within the policy ceiling" has no ceiling values in code. S1 has one agent role (the classifier), and it takes no actions. |
| Policy & approvals | Approval levels apply to actions, which start in S2. |

## Change

| Tab | In S1 | Minimum role to edit |
|---|---|---|
| Members & roles | Read-only: shows the one Owner account and says multi-user comes with ADR-0021 option 3. No invites, role changes or ownership transfer. | — (nothing to edit) |
| Sources | Shows each source, its status and last scan. The only edit is an **on/off switch per source**: versioned with the other settings, restorable, audited, and read at the next scan with no restart. Connection details and credential references stay in instance configuration and are never shown. Add, edit, scope filters, noise rules, look-back and "test connection" wait for a later CR and an ADR. | **Maintainer**, as §5.6 already says |
| Agents | Read-only: classifier model, second-opinion mode, batch-accept rule (off for `qwen3.8-27b`), redaction on and failing closed. | — (editing comes in S2) |
| Policy & approvals | Read-only: says approval levels and ceilings come with actions in S2. | — (editing comes in S2) |

A source that is off is recorded in the run as skipped. It does not make the run partial. "Scan now" on that source records the skip instead of refusing.

US-9's acceptance case "a Maintainer adds a source … Test connection" moves out of S1 with source editing.

## Impact

| Area | Impact |
|---|---|
| PRD sections | S1 §5.6 (v0.8): an "S1 scope" note under the tabs table |
| ADRs | none; ADR-0010 and ADR-0020 unchanged |
| Code | built in 83ad402, except the switch's role: it was built as Owner only and changes to Maintainer |
| Schedule | inside week 4 |

## Decision

Accepted. Each tab shows real state in S1 instead of a placeholder. Nothing editable arrives before the thing that would make the edit safe: more accounts for Members, an ADR on credential references for Sources, actions for Agents and Policy.

The switch's role: the requirements session told the build session "Owner only", which was not part of the lead's decision and contradicts §5.6. §5.6 stands: Maintainer.

## Implementation

Tabs in 83ad402. The switch at Maintainer in 235e763: server check, disabled reason, and tests through the endpoint (a Member gets 403 and an audit row, a Maintainer saves). Restoring a version stays with the Owner (ADR-0010 §3).
