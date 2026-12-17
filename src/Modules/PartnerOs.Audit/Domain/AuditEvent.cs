namespace PartnerOs.Audit.Domain;

internal enum AuditDecision
{
    Allow,
    Deny,
    NeedsApproval,
}

/// <summary>
/// An audited action by a human or an agent (PRD S1 §7, ADR-0003 §3). Append-only: no setters after creation.
/// </summary>
internal sealed class AuditEvent
{
    private AuditEvent()
    {
    }

    public Guid Id { get; private set; }

    public Guid WorkspaceId { get; private set; }

    /// <summary>"user:&lt;id&gt;", "agent:&lt;role&gt;@&lt;version&gt;" or "system".</summary>
    public string Actor { get; private set; } = string.Empty;

    public string Action { get; private set; } = string.Empty;

    public string Target { get; private set; } = string.Empty;

    /// <summary>Risk level L0–L3, stored as 0–3.</summary>
    public short Level { get; private set; }

    public AuditDecision Decision { get; private set; }

    public DateTimeOffset At { get; private set; }

    public string? TraceId { get; private set; }

    /// <summary>Structured details such as before/after values (JSON). Never secrets or raw source bodies.</summary>
    public string? Details { get; private set; }

    /// <summary>State and changed fields before the action (JSON, tokenized form; ADR-0019 §4, cond. 3).</summary>
    public string? Before { get; private set; }

    /// <summary>State and changed fields after the action (JSON, tokenized form).</summary>
    public string? After { get; private set; }

    public static AuditEvent Record(
        Guid workspaceId, string actor, string action, string target, short level,
        AuditDecision decision, DateTimeOffset at, string? traceId = null, string? details = null, Guid? id = null,
        string? before = null, string? after = null)
    {
        if (!AuditActor.IsValid(actor))
        {
            throw new ArgumentException($"Actor '{actor}' is not user:<id>, agent:<role>@<version> or system.", nameof(actor));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(level);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(level, (short)3);
        ArgumentException.ThrowIfNullOrWhiteSpace(action);
        return new AuditEvent
        {
            Id = id ?? Guid.CreateVersion7(),
            WorkspaceId = workspaceId,
            Actor = actor,
            Action = action,
            Target = target,
            Level = level,
            Decision = decision,
            At = at,
            TraceId = traceId,
            Details = details,
            Before = before,
            After = after,
        };
    }
}
