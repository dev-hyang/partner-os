namespace PartnerOs.Triage.Domain;

/// <summary>
/// One token of a workspace's redaction map (ADR-0018 §6): <c>[PERSON_3]</c> stands for a value that never leaves the
/// device. Never logged, traced or exported; read only by the local draft renderers.
/// </summary>
internal sealed class RedactionMapRecord
{
    public const int MaxValue = 500;

    private RedactionMapRecord()
    {
    }

    public RedactionMapRecord(Guid workspaceId, string token, string kind, string value, DateTimeOffset createdAt)
    {
        WorkspaceId = workspaceId;
        Token = token;
        Kind = kind;
        Value = value.Length > MaxValue ? value[..MaxValue] : value;
        CreatedAt = createdAt;
    }

    public Guid WorkspaceId { get; private set; }

    public string Token { get; private set; } = "";

    public string Kind { get; private set; } = "";

    public string Value { get; private set; } = "";

    public DateTimeOffset CreatedAt { get; private set; }
}

/// <summary>A credential seen in a signal: its fingerprint, never the value (ADR-0018 §4).</summary>
internal sealed class SecretFingerprintRecord
{
    private SecretFingerprintRecord()
    {
    }

    public SecretFingerprintRecord(Guid workspaceId, string signalKey, string kind, string fingerprint, DateTimeOffset seenAt)
    {
        Id = Guid.NewGuid();
        WorkspaceId = workspaceId;
        SignalKey = signalKey;
        Kind = kind;
        Fingerprint = fingerprint;
        SeenAt = seenAt;
    }

    public Guid Id { get; private set; }

    public Guid WorkspaceId { get; private set; }

    public string SignalKey { get; private set; } = "";

    public string Kind { get; private set; } = "";

    public string Fingerprint { get; private set; } = "";

    public DateTimeOffset SeenAt { get; private set; }
}
