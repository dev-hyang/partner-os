using Cronos;

namespace PartnerOs.Scheduling.Cron;

/// <summary>
/// A parsed cron expression in an IANA time zone (ADR-0009 §2). Five fields (minute hour day month weekday). Fire
/// times are computed by Cronos and returned in UTC, which is what Postgres stores. Cronos handles DST: a skipped
/// local time fires once right after the gap, and a repeated local time fires once.
/// </summary>
internal sealed class CronSchedule
{
    private readonly CronExpression expression;

    private CronSchedule(CronExpression expression, TimeZoneInfo timeZone)
    {
        this.expression = expression;
        TimeZone = timeZone;
    }

    public TimeZoneInfo TimeZone { get; }

    /// <summary>Parses and validates; the error names the invalid part (PRD S1 US-7).</summary>
    public static bool TryParse(string cron, string timeZoneId, out CronSchedule? schedule, out string? error)
    {
        schedule = null;
        if (!TryFindTimeZone(timeZoneId, out var timeZone))
        {
            error = $"Unknown time zone '{timeZoneId}'. Use an IANA id such as America/Chicago.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(cron) || cron.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length != 5)
        {
            error = "A cron expression needs 5 fields: minute hour day-of-month month day-of-week.";
            return false;
        }

        try
        {
            schedule = new CronSchedule(CronExpression.Parse(cron, CronFormat.Standard), timeZone);
            error = null;
            return true;
        }
        catch (CronFormatException ex)
        {
            // Cronos names the field, for example "Months: Value of Months field is out of range".
            error = $"Invalid cron expression: {ex.Message}";
            return false;
        }
    }

    public static CronSchedule Parse(string cron, string timeZoneId) =>
        TryParse(cron, timeZoneId, out var schedule, out var error) ? schedule! : throw new FormatException(error);

    /// <summary>The next <paramref name="count"/> fire times after <paramref name="from"/>, in UTC (the page shows 3).</summary>
    public IReadOnlyList<DateTimeOffset> Next(DateTimeOffset from, int count)
    {
        var result = new List<DateTimeOffset>(count);
        var cursor = from;
        while (result.Count < count)
        {
            var next = expression.GetNextOccurrence(cursor, TimeZone);
            if (next is null)
            {
                break;
            }

            result.Add(next.Value.ToUniversalTime());
            cursor = next.Value;
        }

        return result;
    }

    /// <summary>Fire times in (<paramref name="after"/>, <paramref name="until"/>], oldest first, in UTC.</summary>
    public IEnumerable<DateTimeOffset> Between(DateTimeOffset after, DateTimeOffset until) =>
        after >= until
            ? []
            : expression.GetOccurrences(after, until, TimeZone, fromInclusive: false, toInclusive: true).Select(f => f.ToUniversalTime());

    private static bool TryFindTimeZone(string id, out TimeZoneInfo timeZone)
    {
        timeZone = TimeZoneInfo.Utc;
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        try
        {
            timeZone = TimeZoneInfo.FindSystemTimeZoneById(id);
            return true;
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return false;
        }
    }
}
