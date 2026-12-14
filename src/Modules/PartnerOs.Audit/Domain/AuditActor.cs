using System.Text.RegularExpressions;

namespace PartnerOs.Audit.Domain;

/// <summary>Actor naming from ADR-0003 §1: agents act as agent:&lt;role&gt;@&lt;version&gt;.</summary>
internal static partial class AuditActor
{
    public const string System = "system";

    public static bool IsValid(string actor) =>
        actor == System || UserPattern().IsMatch(actor) || AgentPattern().IsMatch(actor);

    [GeneratedRegex(@"^user:[A-Za-z0-9._@-]{1,200}$")]
    private static partial Regex UserPattern();

    [GeneratedRegex(@"^agent:[a-z][a-z0-9-]{0,40}@[0-9A-Za-z.+-]{1,40}$")]
    private static partial Regex AgentPattern();
}
