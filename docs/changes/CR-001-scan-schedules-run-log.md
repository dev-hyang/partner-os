# CR-001: Scan schedules, manual scan and per-run audit log

| | |
|---|---|
| Status | Implemented (0cb8c37) |
| Raised | 2026-12-13 by the lead |
| Decided | 2026-12-13 |
| Slice | S1 |

## Why
In the legacy `/partner` CLI, scheduled scans that fail or partly fail go unnoticed. The only way to find out is to read the low-level state files after the fact. A scan has to be visible, controllable and auditable from the UI.

## Change
- A schedules page: cron or presets, time zone, sources, look-back window, and a preview of the next 3 fire times.
- **Scan now**, for all sources or selected ones.
- Only one run per source at a time. An overlapping trigger is recorded as `skipped`, not queued.
- A run record per scan: trigger, status, and per-source cursors, counts, tokens and cost. Plus a step event timeline with redacted errors.
- A failure banner until someone acknowledges it; `missed` runs get one catch-up run; cancel, retry and pause all; 90-day retention.

## Impact
| Area | Impact |
|---|---|
| PRD sections | S1 §5.4 (new), US-7, US-8, data model (`ScanSchedule`, `ScanRun`, `ScanRunSource`, `ScanRunEvent`) |
| ADRs | New ADR-0009 |
| Schedule | Scheduler backend in week 2, its UI in week 3 |
| Work already done | None affected (design phase) |

## Decision
Accepted. The run log is treated as domain data, not plain log lines, so the UI can show it and tests can assert on it.

## Implementation
Design: commit a52c735. Code: scheduler and run log backend in week 2; schedules page, run log UI, scan now, retry, cancel, acknowledge banner and pause all on 2026-12-17 (0c6211b). 90-day run retention on 2026-12-22 (0cb8c37): a daily pass deletes run records older than `Scheduling:RunRetentionDays` (default 90) with their per-source rows and step events, and audits each batch as `run.retention`. Runs still running are kept. Failed or partial runs nobody has acknowledged are kept until `Scheduling:UnacknowledgedRunCapDays` (default 365; lead's decision, 2026-12-22, 8f26dbd), then deleted and counted separately in the same audit entry. Schedule versions (PRD §5.6) are proposed separately in ADR-0020.
