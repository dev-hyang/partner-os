# ADR-0009: Scan scheduling with persisted schedules, a single-runner lock, and a first-class run log

- Status: Accepted
- Date: 2026-12-13
- Deciders: Tech Lead
- Related: PRD S1 §5.4, US-7, US-8; ADR-0002, ADR-0003

## Context

- The CLI-based `/partner` scheduled job fails silently: errors show up only in low-level files and are noticed late. Visibility of each scan is a product requirement, not an operational afterthought.
- Schedules are user data. The UI edits them and needs time zones, next-fire previews and audit.
- The app is a single process today (ADR-0002) but may run as two instances during a deploy. A scan must not run twice for the same source at the same time.
- Missed fires (app down, laptop asleep) must be visible and caught up at most once.

## Decision

1. **Schedules live in Postgres** (`ScanSchedule`), not in config files. Every change writes an `AuditEvent` with the before and after values.
2. **Scheduler = one `BackgroundService` + Cronos.** Every 15 s it computes due fires from the stored schedules (with time zones) and enqueues runs. Cronos is a small, well-tested cron parser that supports seconds and time zones. Missed fires found at startup are recorded as `missed`, and one catch-up run happens if the fire is still inside `catchUpWindow`.
3. **Single runner per source** through a Postgres advisory lock keyed by source. A trigger that cannot take the lock creates a `skipped` run with its reason. This works across instances with no extra infrastructure.
4. **Manual "scan now" and retry** go through the same queue and pipeline as scheduled runs. The only difference is `trigger = user`.
5. **The run log is domain data, not logging.** `ScanRun`, `ScanRunSource` and `ScanRunEvent` are written by the pipeline as it goes, so the UI can show live progress. Application logs and OTel traces stay for operators, and each event carries `traceId` to link to them.
6. **Redaction by construction.** Events are created through a `RunEventWriter` that accepts structured fields: counts, step, an error type, and a message passed through a redactor that drops secret-like strings and caps the length. It has no overload that takes a raw source body. A unit test enforces this.
7. **Partial failure is a status.** Each source runs independently inside a run, so one failing source makes the run `partial`, not `failed`. Retries use exponential backoff with jitter (Polly), at most 3 per source.

## Options considered

| Option | Pros | Cons |
|---|---|---|
| BackgroundService + Cronos + advisory lock (chosen) | Small, transparent, testable; schedules and runs are plain tables the UI owns | We build the run-log UI ourselves (wanted anyway) |
| Hangfire | Mature; built-in dashboard; retries | Its dashboard shows jobs, not domain counts; a second schema and model; the dashboard would duplicate our UI |
| Quartz.NET (persistent store) | Rich triggers, clustering | Heavier configuration and its own tables; more than S1 needs |
| OS / cloud scheduler calling an endpoint | No in-app scheduler | Splits configuration away from the UI; harder to show and audit per run |

## Consequences

- Positive: every scan, whether scheduled, manual, skipped or missed, leaves a visible record with counts, cost and errors. This removes the "found out too late" failure mode of the CLI job.
- Negative: we own scheduler edge cases (DST transitions, clock skew). These are covered by unit tests with a fake clock that cross both DST boundaries in `America/Chicago`.
- Follow-ups: a fake `IClock`; a DST test suite; a run-retention cleanup job (90 days); an S2 notification channel for failed runs.

## How we will know it was wrong

Schedules need complex calendars (holidays, dependencies between jobs), or the app scales to many instances where advisory locks cause contention. In either case, re-evaluate Quartz.NET or an external workflow engine (see ADR-0002).
