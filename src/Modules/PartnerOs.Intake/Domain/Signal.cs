using PartnerOs.Intake.Contracts;
using PartnerOs.Intake.Matching;

namespace PartnerOs.Intake.Domain;

/// <summary>A stored signal (PRD S1 §7). Ingest is idempotent on (workspace, source, sourceId, version).</summary>
internal sealed class Signal
{
    public const int MaxTitleLength = 500;

    private Signal()
    {
    }

    public Guid Id { get; private set; }

    public Guid WorkspaceId { get; private set; }

    public string Source { get; private set; } = string.Empty;

    public string SourceId { get; private set; } = string.Empty;

    public string Version { get; private set; } = string.Empty;

    /// <summary>Adapter family (fixture or mcp); the work-instance guard looks for fixture rows.</summary>
    public string Origin { get; private set; } = string.Empty;

    public string Url { get; private set; } = string.Empty;

    public string Author { get; private set; } = string.Empty;

    public DateTimeOffset ReceivedAt { get; private set; }

    public DateTimeOffset FetchedAt { get; private set; }

    public string Title { get; private set; } = string.Empty;

    /// <summary>Stored as-is; rendered only as quoted text (ADR-0006).</summary>
    public string Body { get; private set; } = string.Empty;

    public bool Untrusted { get; private set; } = true;

    /// <summary>"keep" or "drop", set by the filter step; null until filtered.</summary>
    public string? FilterDecision { get; private set; }

    /// <summary>The rule code that dropped the signal (US-1: the filter log records why); null when kept.</summary>
    public string? FilterReason { get; private set; }

    /// <summary>Source-specific fields mapped without interpretation (thread, channel, bot flag, headers).</summary>
    public Dictionary<string, string> Attributes { get; private set; } = [];

    /// <summary>What the signal belongs to: its thread, issue or merge request (ADR-0008 §3).</summary>
    public List<string> OwnReferences { get; private set; } = [];

    /// <summary>Keys its text names, such as ticket keys; matched to other signals without a model (ADR-0008 §3).</summary>
    public List<string> MentionedReferences { get; private set; } = [];

    /// <summary>Identifier-like tokens, lower-cased, for the lexical channel (ADR-0008 §2).</summary>
    public List<string> IdentifierTokens { get; private set; } = [];

    public static Signal From(NormalizedSignal normalized, Guid workspaceId) => From(normalized, workspaceId, Guid.CreateVersion7());

    public static Signal From(NormalizedSignal normalized, Guid workspaceId, Guid id)
    {
        var references = SignalReferences.Of(normalized);
        return new Signal
        {
            Id = id,
            WorkspaceId = workspaceId,
            Source = normalized.Provenance.Source,
            SourceId = normalized.Provenance.SourceId,
            Version = normalized.Provenance.Version,
            Origin = normalized.Provenance.Origin,
            Url = normalized.Provenance.Url.ToString(),
            Author = normalized.Author,
            ReceivedAt = normalized.ReceivedAt,
            FetchedAt = normalized.Provenance.FetchedAt,
            Title = normalized.Title.Length > MaxTitleLength ? normalized.Title[..MaxTitleLength] : normalized.Title,
            Body = normalized.Body,
            Untrusted = normalized.Untrusted,
            Attributes = new Dictionary<string, string>(normalized.Attributes),
            OwnReferences = [.. references.Own],
            MentionedReferences = [.. references.Mentions],
            IdentifierTokens = [.. references.Ids.Select(Matching.IdentifierTokens.Key)],
        };
    }

    public void RecordFilter(string decision, string? reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(decision);
        FilterDecision = decision;
        FilterReason = reason;
    }
}
