namespace PartnerOs.Triage.Redaction;

/// <summary>What a placeholder stands for (ADR-0018 §2). The token text is <c>[KIND_n]</c>, numbered per workspace.</summary>
internal enum RedactionKind
{
    Person,
    Email,
    Phone,
    Customer,
    Host,
    Id,
    Url,
    Project,
}

internal static class RedactionKinds
{
    public static string Name(RedactionKind kind) => kind.ToString().ToUpperInvariant();

    public static string Token(RedactionKind kind, int number) => $"{Name(kind)}_{number}";

    /// <summary>The counter names used on traces and in the run log (never values).</summary>
    public const string Secret = "secret";
    public const string Code = "code";

    public static string Counter(RedactionKind kind) => kind.ToString().ToLowerInvariant();
}
