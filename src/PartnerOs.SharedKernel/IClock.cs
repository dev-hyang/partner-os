namespace PartnerOs.SharedKernel;

/// <summary>Time source; tests use a fake so schedules and DST cases are deterministic (ADR-0009).</summary>
public interface IClock
{
    DateTimeOffset UtcNow { get; }
}

public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
