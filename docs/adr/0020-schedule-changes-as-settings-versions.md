# ADR-0020: Schedule changes become Schedules-tab settings versions through an event to Access

- Status: Proposed
- Date: 2026-12-17
- Deciders: Tech Lead
- Related: PRD S1 §5.4, §5.6, US-9; ADR-0009 §1, ADR-0010 §3, ADR-0013, ADR-0014, ADR-0019

## Context

- ADR-0009 §1 keeps schedules as rows in the Scheduling module (`scheduling.scan_schedules`). The scheduler reads them every 15 s, and the schedules API edits them.
- ADR-0010 §3 stores each settings tab as a versioned JSON document in Access (`SettingsVersion`: who, when, diff, snapshot), and lets an Owner restore any version. PRD §5.6 lists **Schedules** as one of those tabs, and US-9 asks that every settings change store a new version that can be restored.
- The schedules page ships now (week 3). Each change already writes an audit event with the before and after values (PRD §5.4). The Settings tabs, including versioning and restore, are planned for week 4 (PRD §11).
- Modules talk only through contracts or events (ADR-0002, ADR-0014). Access may not read Scheduling's tables, and Scheduling may not write Access's tables.
- What we do not know yet: whether the other tabs (Sources, Agents) also end up as rows in their own module. If they do, this choice sets the pattern for them.

## Decision

Scheduling stays the owner of schedule rows. After every committed schedule change (create, update, enable or disable, pause all), Scheduling adds an integration event `SettingsChanged` to its outbox. The event carries the tab name `schedules`, the actor, the time and the complete Schedules snapshot (every schedule of the workspace, with no secrets). Access consumes it and stores the next `SettingsVersion`, with the diff computed against the previous one.

A restore runs the other way. Access sends the chosen snapshot to Scheduling through a contract (`IScheduleSettings.RestoreAsync`). Scheduling applies it as one change, which then produces a new version as above. The restore is itself a new version (ADR-0010 §3).

Not built in this slice. Until it is accepted and built, schedule changes are audited (before and after) but not versioned.

## Options considered

| Option | Pros | Cons |
|---|---|---|
| Rows in Scheduling, snapshot event to Access (chosen) | The scheduler keeps reading plain rows; versioning stays in one place (Access) for every tab; it uses the outbox the modules already have | Access stores a copy of the snapshot; a restore needs a contract back into Scheduling |
| Schedules as a settings document in Access; Scheduling reads it through a contract | One source of truth, the same as the other tabs | Reverses ADR-0009 §1; the scheduler depends on Access on every tick; `LastFiredAt` still needs a row in Scheduling |
| Scheduling keeps its own version table | No cross-module flow | A second versioning and restore implementation; the Settings UI has to merge two histories |

## Consequences

- Positive: schedules get the same history and restore as every other tab, and the scheduler is unchanged.
- Negative / accepted costs: versions arrive asynchronously through the outbox, so the history can briefly lag the change. The snapshot is duplicated in Access.
- Follow-ups: the `SettingsChanged` event in a shared contract, and its consumer in Access; `IScheduleSettings.RestoreAsync`; `ScanRun.SettingsVersionId` set from the latest Schedules version when a run starts.

## How we will know it was wrong

Restores fail or diverge, because the snapshot Access holds no longer matches what Scheduling can apply. Or more tabs need two-way flows like this one, and a settings document owned by Access would be simpler overall.
