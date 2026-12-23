using PartnerOs.SharedKernel;

namespace PartnerOs.Audit.Contracts;

/// <summary>
/// Asks the Audit module to record an action (ADR-0019 §4). Saved in the acting module's transaction and delivered
/// through its outbox, so the action and its audit row cannot disagree. <see cref="Before"/> and <see cref="After"/>
/// hold JSON with the state and changed fields only: never source text, never restored personal data.
/// </summary>
/// <param name="Actor"><c>user:&lt;id&gt;</c>, <c>agent:&lt;role&gt;@&lt;version&gt;</c> or <c>system</c>.</param>
/// <param name="Action">A dotted verb, for example <c>candidate.accept</c>.</param>
/// <param name="Target">What was acted on, for example <c>candidate:&lt;id&gt;</c>.</param>
/// <param name="Level">Risk level L0–L3 as 0–3 (ADR-0003).</param>
/// <param name="Decision"><c>allow</c>, <c>deny</c> or <c>needs_approval</c>.</param>
public sealed record AuditRequested(
    Guid EventId,
    Guid WorkspaceId,
    DateTimeOffset OccurredAt,
    string Actor,
    string Action,
    string Target,
    short Level,
    string Decision,
    string? Before,
    string? After,
    string? TraceId) : IIntegrationEvent
{
    /// <summary>The stable name in the outbox; never a CLR type name.</summary>
    public const string EventName = "audit.requested";

    /// <summary>The action of a refused call (ADR-0019 §2); only a Maintainer or the Owner sees these rows (CR-011).</summary>
    public const string AccessDenied = "access.denied";
}
