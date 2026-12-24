using System.Globalization;
using System.Text;

namespace PartnerOs.Triage.Api;

/// <summary>
/// Keyset position in the queue. By urgency: rank desc, then most recently updated, then id. Newest first: the latest
/// message's time, then id, with no rank.
/// </summary>
internal sealed record QueueCursor(int? Rank, DateTimeOffset At, Guid Id)
{
    private const string NoRank = "newest";

    /// <summary>A cursor continues only the order it came from.</summary>
    public bool Fits(QueueSort sort) => Rank is null == (sort == QueueSort.Newest);

    public string Encode() => Convert.ToBase64String(Encoding.UTF8.GetBytes(
        string.Create(CultureInfo.InvariantCulture, $"{Rank?.ToString(CultureInfo.InvariantCulture) ?? NoRank}|{At.UtcTicks}|{Id:N}")));

    /// <summary>Null for a missing or malformed cursor: the endpoint answers 400 for the latter.</summary>
    public static bool TryDecode(string? text, out QueueCursor? cursor)
    {
        cursor = null;
        if (string.IsNullOrEmpty(text))
        {
            return true;
        }

        try
        {
            var parts = Encoding.UTF8.GetString(Convert.FromBase64String(text)).Split('|');
            if (parts.Length == 3
                && TryRank(parts[0], out var rank)
                && long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var ticks)
                && Guid.TryParseExact(parts[2], "N", out var id))
            {
                cursor = new QueueCursor(rank, new DateTimeOffset(ticks, TimeSpan.Zero), id);
                return true;
            }
        }
        catch (FormatException)
        {
        }

        return false;
    }

    private static bool TryRank(string text, out int? rank)
    {
        var isNumber = int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value);
        rank = isNumber ? value : null;
        return isNumber || text == NoRank;
    }
}
