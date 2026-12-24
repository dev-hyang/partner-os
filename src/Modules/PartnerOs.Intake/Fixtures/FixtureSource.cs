using System.Globalization;
using System.Text.Json;
using PartnerOs.Intake.Contracts;
using PartnerOs.Intake.Mapping;
using PartnerOs.SharedKernel;

namespace PartnerOs.Intake.Fixtures;

/// <summary>
/// Reads one synthetic fixture file (eval/scenarios/s1/sources/*.json) and serves it through the
/// source port (ADR-0004, ADR-0005). The cursor is the number of items already returned.
/// </summary>
internal sealed class FixtureSource(string source, string filePath, IClock clock, int pageSize = 50) : ISignalSource
{
    public const string FixtureVersion = "1";

    public string Source { get; } = source;

    public string Origin => SignalOrigins.Fixture;

    public async Task<SourcePage> PollAsync(string? cursor, CancellationToken cancellationToken)
    {
        var all = await LoadAsync(cancellationToken);
        var offset = ParseCursor(cursor, all.Count);
        var page = all.Skip(offset).Take(pageSize).ToList();
        var next = offset + page.Count;
        return new SourcePage(page, next.ToString(CultureInfo.InvariantCulture));
    }

    public async Task<NormalizedSignal?> GetAsync(string sourceId, CancellationToken cancellationToken)
    {
        var all = await LoadAsync(cancellationToken);
        return all.FirstOrDefault(s => s.Provenance.SourceId == sourceId);
    }

    private async Task<IReadOnlyList<NormalizedSignal>> LoadAsync(CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(filePath);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        var root = document.RootElement;
        var fileSource = root.GetProperty("source").GetString();
        if (!string.Equals(fileSource, Source, StringComparison.Ordinal))
        {
            throw new InvalidDataException($"Fixture file is for source '{fileSource}', expected '{Source}'.");
        }

        var fetchedAt = clock.UtcNow;
        return root.GetProperty("items").EnumerateArray()
            .Select(item => SourceItemMapper.Map(Source, item, Provenance(item, fetchedAt)))
            .ToList();
    }

    private SourceProvenance Provenance(JsonElement item, DateTimeOffset fetchedAt)
    {
        var id = item.GetProperty("id").GetString() ?? string.Empty;
        return new SourceProvenance(Source, id, FixtureVersion, new Uri($"fixture://{Source}/{id}"), fetchedAt, SignalOrigins.Fixture);
    }

    private static int ParseCursor(string? cursor, int count)
    {
        if (string.IsNullOrEmpty(cursor))
        {
            return 0;
        }

        if (!int.TryParse(cursor, NumberStyles.None, CultureInfo.InvariantCulture, out var offset) || offset > count)
        {
            throw new ArgumentException($"Invalid fixture cursor '{cursor}'.", nameof(cursor));
        }

        return offset;
    }
}
