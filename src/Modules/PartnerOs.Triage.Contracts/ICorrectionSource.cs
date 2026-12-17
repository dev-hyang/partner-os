namespace PartnerOs.Triage.Contracts;

/// <summary>
/// One person's correction of a classifier answer, as a labeled example for the eval (ADR-0019 §5). Signal keys and
/// codes only: no signal text, no reviewer identity.
/// </summary>
/// <param name="Field">type, urgency, service or duplicate.</param>
/// <param name="ModelValue">What the classifier said; "none" when it gave nothing (for duplicate: not a duplicate).</param>
/// <param name="CorrectedValue">What the person set. For duplicate, the key of the signal it is the same need as, or "none".</param>
public sealed record CorrectionExample(
    string SignalKey,
    string Source,
    string Field,
    string ModelValue,
    string CorrectedValue,
    string? Model,
    string? PromptVersion,
    DateTimeOffset CorrectedAt);

/// <summary>Reads a workspace's corrections for <c>PartnerOs.Host corrections export</c>, oldest first.</summary>
public interface ICorrectionSource
{
    Task<IReadOnlyList<CorrectionExample>> ReadAsync(Guid workspaceId, CancellationToken cancellationToken);
}
