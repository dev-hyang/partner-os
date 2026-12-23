using System.Globalization;

namespace PartnerOs.SharedKernel;

/// <summary>Where a newest-first page ended: the last row's time, then its id for rows of the same instant.</summary>
public sealed record TimeCursor(DateTimeOffset At, Guid Id)
{
    public string Encode() => string.Create(CultureInfo.InvariantCulture, $"{At.UtcTicks}_{Id:N}");

    /// <summary>True with a null cursor for no text (the first page); false for text that is not a cursor.</summary>
    public static bool TryDecode(string? text, out TimeCursor? cursor)
    {
        cursor = null;
        if (string.IsNullOrEmpty(text))
        {
            return true;
        }

        var parts = text.Split('_');
        if (parts.Length != 2 || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
            || ticks > DateTimeOffset.MaxValue.UtcTicks || !Guid.TryParse(parts[1], out var id))
        {
            return false;
        }

        cursor = new TimeCursor(new DateTimeOffset(ticks, TimeSpan.Zero), id);
        return true;
    }
}
