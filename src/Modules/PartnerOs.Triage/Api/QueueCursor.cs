using System.Globalization;
using System.Text;

namespace PartnerOs.Triage.Api;

/// <summary>Keyset position in the queue order: urgency rank desc, then most recently updated, then id.</summary>
internal sealed record QueueCursor(int Rank, DateTimeOffset UpdatedAt, Guid Id)
{
    public string Encode() => Convert.ToBase64String(Encoding.UTF8.GetBytes(
        string.Create(CultureInfo.InvariantCulture, $"{Rank}|{UpdatedAt.UtcTicks}|{Id:N}")));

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
                && int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var rank)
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
}
