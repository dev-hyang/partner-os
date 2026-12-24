using PartnerOs.Intake.Contracts;

namespace PartnerOs.Scheduling.Api;

// Shapes of /api/v1/schedules and /api/v1/runs (PRD S1 §5.4). Durations are whole minutes; times are UTC.
// The run log carries counts, cost, codes and redacted errors only: never signal text (ADR-0009 §6).

/// <param name="Revision">The revision the editor saw; a stale one gets 409. Omit when creating.</param>
/// <param name="Sources">Empty = every configured source.</param>
internal sealed record ScheduleRequest(
    string? Name, string? Cron, string? TimeZone, IReadOnlyList<string>? Sources, int? LookBackMinutes, int? CatchUpMinutes,
    bool? Enabled, int? Revision);

internal sealed record ScheduleView(
    Guid Id, string Name, string Cron, string TimeZone, IReadOnlyList<string> Sources, int LookBackMinutes, int CatchUpMinutes,
    bool Enabled, IReadOnlyList<DateTimeOffset> NextFires, RunBrief? LastRun, string UpdatedBy, DateTimeOffset UpdatedAt, int Revision);

internal sealed record RunBrief(Guid Id, string Status, DateTimeOffset StartedAt);

/// <param name="Sources">The configured sources a schedule or a scan can name.</param>
/// <param name="Paused">Who paused every schedule and when; null while they run ("Pause all", ADR-0020 condition 4).</param>
internal sealed record SchedulesView(IReadOnlyList<ScheduleView> Schedules, IReadOnlyList<string> Sources, PausedView? Paused);

internal sealed record PausedView(DateTimeOffset At, string By);

internal sealed record NextFiresView(IReadOnlyList<DateTimeOffset> Fires);

/// <param name="Sources">Empty or null = every configured source.</param>
internal sealed record ScanNowBody(IReadOnlyList<string>? Sources, int? LookBackMinutes);

/// <param name="ScheduleName">The schedule's current name when the trigger is <c>schedule:&lt;id&gt;</c>.</param>
/// <param name="Errors">Error-level events in the run's timeline.</param>
internal sealed record RunItem(
    Guid Id, string Trigger, string? ScheduleName, string Status, string? Reason, DateTimeOffset StartedAt, DateTimeOffset? EndedAt,
    IReadOnlyList<string> Sources, int Tokens, decimal CostUsd, int Errors, bool NeedsAcknowledgement, DateTimeOffset? AcknowledgedAt,
    Guid? RetryOf, DateTimeOffset? ScheduledFor);

internal sealed record RunPage(IReadOnlyList<RunItem> Items, string? Next);

internal sealed record RunSourceView(
    string Source, string Status, string? CursorBefore, string? CursorAfter, int Fetched, int Filtered, int New, int Duplicates,
    int NeedsHuman, int Retries, string? Error);

internal sealed record RunEventView(DateTimeOffset At, string Level, string Step, string? Source, string Message, string? TraceId);

/// <param name="ScheduleRevision">Finds the Schedules settings version the run used; null for runs from before versioning.</param>
internal sealed record RunDetail(
    RunItem Run, IReadOnlyList<RunSourceView> Sources, IReadOnlyList<RunEventView> Events, bool CanRetry, bool CanCancel, int? ScheduleRevision);

/// <param name="Count">Failed or partial runs nobody has acknowledged yet (PRD S1 US-8).</param>
/// <param name="MissedExports">Bridge sources that are on and whose export missed two intervals (ADR-0022).</param>
internal sealed record BannerView(int Count, RunItem? Latest, IReadOnlyList<MissedExport> MissedExports);

internal sealed record Caller(Guid WorkspaceId, string UserId, string? TraceId);
