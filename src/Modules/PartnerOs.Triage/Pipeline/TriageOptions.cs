namespace PartnerOs.Triage.Pipeline;

/// <summary>Classify-in-the-scan settings (section "Triage", ADR-0017). The Agents settings tab replaces these in week 4.</summary>
internal sealed class TriageOptions
{
    public const string SectionName = "Triage";

    /// <summary>The synthetic service catalog file, relative to the content root; empty = no catalog in the prompt.</summary>
    public string CatalogPath { get; set; } = string.Empty;

    /// <summary>Input plus output tokens per workspace per UTC day (PRD §8); 0 = no limit.</summary>
    public long DailyTokenBudget { get; set; } = 500_000;

    /// <summary>Most signals classified in one call, oldest first; the rest wait for the next run.</summary>
    public int MaxPerCall { get; set; } = 200;

    /// <summary>Failed calls for one signal before it goes to the queue as needs_human.</summary>
    public int MaxAttempts { get; set; } = 3;
}
