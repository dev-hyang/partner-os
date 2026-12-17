using PartnerOs.Scheduling.Cron;

namespace PartnerOs.Scheduling.Domain;

/// <summary>What a person sets on a schedule (PRD S1 §5.4). <paramref name="Sources"/> empty = every configured source.</summary>
internal sealed record ScheduleSpec(
    string Name, string Cron, string TimeZone, IReadOnlyList<string> Sources, TimeSpan LookBack, TimeSpan CatchUpWindow, bool Enabled)
{
    public const int MaxNameLength = 100;
    public static readonly TimeSpan MaxLookBack = TimeSpan.FromDays(30);
    public static readonly TimeSpan MaxCatchUpWindow = TimeSpan.FromHours(24);

    /// <summary>Why the spec cannot be saved, naming the field (US-7); null when it can.</summary>
    public string? Problem(IReadOnlyCollection<string> configuredSources)
    {
        ArgumentNullException.ThrowIfNull(configuredSources);
        if (string.IsNullOrWhiteSpace(Name) || Name.Trim().Length > MaxNameLength)
        {
            return $"name: give a name of 1 to {MaxNameLength} characters.";
        }

        if (!CronSchedule.TryParse(Cron, TimeZone, out _, out var cronError))
        {
            return cronError!.StartsWith("Unknown time zone", StringComparison.Ordinal) ? $"timeZone: {cronError}" : $"cron: {cronError}";
        }

        if (Sources.FirstOrDefault(s => !configuredSources.Contains(s)) is { } unknown)
        {
            return $"sources: '{(unknown.Length > 40 ? unknown[..40] : unknown)}' is not a configured source.";
        }

        if (LookBack <= TimeSpan.Zero || LookBack > MaxLookBack)
        {
            return "lookBackMinutes: use 1 minute to 30 days.";
        }

        return CatchUpWindow < TimeSpan.Zero || CatchUpWindow > MaxCatchUpWindow
            ? "catchUpMinutes: use 0 minutes to 24 hours."
            : null;
    }
}
