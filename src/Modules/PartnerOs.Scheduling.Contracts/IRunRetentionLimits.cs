namespace PartnerOs.Scheduling.Contracts;

/// <summary>
/// What a workspace may choose for its run retention. The instance's configured window is the most it can keep:
/// settings narrow what the instance allows, never widen it (ADR-0010 §2).
/// </summary>
public interface IRunRetentionLimits
{
    int MinDays { get; }

    int MaxDays { get; }
}
