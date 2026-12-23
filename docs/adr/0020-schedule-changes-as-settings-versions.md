# ADR-0020: Schedule changes become Schedules-tab settings versions through an event to Access

- Status: Accepted with conditions (2026-12-17, requirements session): see "Conditions of acceptance". Built in week 4 with the Settings tabs.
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

## Conditions of acceptance (2026-12-17, requirements session)

These override the decision above where they differ.

1. **Ordered, idempotent events.** Scheduling keeps a per-workspace schedule revision that goes up by one with every committed change, and `SettingsChanged` carries it. Access stores versions in revision order and ignores a duplicate or any event at or below the revision it already has, so an out-of-order or repeated delivery can never make an older snapshot the latest version.
2. **Safe restore.**
   - The restore carries the revision it was based on. If Scheduling has changed since, it returns 409 and applies nothing.
   - It replaces the whole set: schedules created after that version are deleted. Their run history (`LastFiredAt`, run log) is kept.
   - It validates every schedule first (cron expression, time zone, referenced sources still exist) and applies all or nothing.
   - Only an Owner may restore (ADR-0010 §3), and the restore is audited.
3. **A run records the revision.** `ScanRun` stores Scheduling's own schedule revision, which is known synchronously when the run starts. The matching `SettingsVersion` is found through that revision, not by taking "the latest version", which may lag.
4. **"Pause all" is operational, not versioned.** It is audited but left out of the snapshot, and a restore never changes it, so restoring an old version cannot silently restart paused schedules.

**Pattern for the other tabs (guidance).** A settings tab is a document owned by Access by default (ADR-0010 §3). Rows in the owning module plus a snapshot event, as here, are used only when that module reads the settings on its hot path, like the scheduler.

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

## As built (2026-12-23, week 4)

All four conditions are built (12c43d3 API, 6e3ef31 UI). Details the conditions left open:

- **Revision:** a row per workspace in `scheduling.schedule_states`, locked by every change, so revisions are consecutive. Schedules from before versioning are published once as revision 0, so the first change can be undone.
- **Late events:** a revision that arrives after a newer one is dropped, as condition 1 says, so the history can miss a version; the latest is always right.
- **Restore:** a removed schedule is kept as a hidden row (`deleted_at`), so its fire position and its name in the run log survive, and undoing the restore brings back the same schedule.
- **Pause all:** a workspace switch with "Resume all". Fires that pass during the pause are neither recorded as missed nor caught up. Schedules disabled one by one stay disabled.
- **Run revision:** `ScanRun.ScheduleRevision`. The unused `settings_version_id` column is dropped (lead approval, 2026-12-23); the migration stops if any row holds a value.

## How we will know it was wrong

Restores fail or diverge, because the snapshot Access holds no longer matches what Scheduling can apply. Or more tabs need two-way flows like this one, and a settings document owned by Access would be simpler overall.
