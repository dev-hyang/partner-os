// Shapes of /api/v1/schedules and /api/v1/runs (src/Modules/PartnerOs.Scheduling/Api/SchedulingModels.cs).
// The run log holds counts, cost, codes and redacted errors only: never signal text (ADR-0009 §6).

export interface RunBrief {
  id: string;
  status: string;
  startedAt: string;
}

export interface Schedule {
  id: string;
  name: string;
  cron: string;
  timeZone: string;
  /** Empty = every configured source. */
  sources: string[];
  lookBackMinutes: number;
  catchUpMinutes: number;
  enabled: boolean;
  /** UTC; shown in the schedule's own time zone. */
  nextFires: string[];
  lastRun: RunBrief | null;
  updatedBy: string;
  updatedAt: string;
  /** Sent back with every change; a stale one gets 409. */
  revision: number;
}

export interface SchedulesView {
  schedules: Schedule[];
  sources: string[];
  /** Set while "Pause all" is on. */
  paused: { at: string; by: string } | null;
}

export interface ScheduleInput {
  name: string;
  cron: string;
  timeZone: string;
  sources: string[];
  lookBackMinutes: number;
  catchUpMinutes: number;
  enabled: boolean;
  revision?: number;
}

export interface RunItem {
  id: string;
  trigger: string;
  scheduleName: string | null;
  status: string;
  reason: string | null;
  startedAt: string;
  endedAt: string | null;
  sources: string[];
  tokens: number;
  costUsd: number;
  errors: number;
  needsAcknowledgement: boolean;
  acknowledgedAt: string | null;
  retryOf: string | null;
  scheduledFor: string | null;
}

export interface RunPage {
  items: RunItem[];
  next: string | null;
}

export interface RunSource {
  source: string;
  status: string;
  cursorBefore: string | null;
  cursorAfter: string | null;
  fetched: number;
  filtered: number;
  new: number;
  duplicates: number;
  needsHuman: number;
  retries: number;
  error: string | null;
}

export interface RunEvent {
  at: string;
  level: string;
  step: string;
  source: string | null;
  message: string;
  traceId: string | null;
}

export interface RunDetail {
  run: RunItem;
  sources: RunSource[];
  events: RunEvent[];
  canRetry: boolean;
  canCancel: boolean;
  /** Finds the Schedules settings version the run used; null for runs from before versioning. */
  scheduleRevision: number | null;
}

/** A source fed by the connector export whose last two exports did not run (ADR-0022). */
export interface MissedExport {
  source: string;
  /** Null when no export has ever been seen. */
  lastExportAt: string | null;
}

export interface Banner {
  count: number;
  latest: RunItem | null;
  missedExports: MissedExport[];
}
