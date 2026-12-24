using PartnerOs.Intake.Contracts;
using PartnerOs.Triage.Contracts;

namespace PartnerOs.Host.Environment;

internal enum InstanceKind
{
    Demo,
    Work,
}

internal sealed record ConfiguredSource(string Name, string Kind);

internal sealed record GuardInput(
    string? Environment,
    IReadOnlyList<ConfiguredSource> Sources,
    bool FixtureSeedFound,
    IReadOnlyList<OutboundModel>? Models = null,
    IReadOnlyList<string>? ApprovedEndpoints = null,
    IReadOnlyList<string>? ListenUrls = null,
    IReadOnlyList<string>? ReadableInboxFolders = null);

/// <summary>
/// The PARTNEROS_ENV guard (ADR-0011 §5): demo runs on fixtures only, and work never sees the fixture seed. In work,
/// every model endpoint off the device must be behind the redaction layer and on the instance's approved list
/// (ADR-0016, ADR-0018 §1), and no one else may read the connector bridge's inbox (ADR-0022 §5).
/// Pure function so every rule is unit-tested; <see cref="EnvironmentGuardService"/> feeds it at startup.
/// </summary>
internal static class EnvironmentGuard
{
    public const string VariableName = "PARTNEROS_ENV";

    public static bool TryParse(string? value, out InstanceKind kind)
    {
        kind = default;
        return value switch
        {
            "demo" => Assign(InstanceKind.Demo, out kind),
            "work" => Assign(InstanceKind.Work, out kind),
            _ => false,
        };
    }

    public static IReadOnlyList<string> Violations(GuardInput input)
    {
        if (!TryParse(input.Environment, out var kind))
        {
            return [$"{VariableName} must be 'demo' or 'work' (got '{input.Environment ?? "<unset>"}')."];
        }

        var violations = kind == InstanceKind.Demo ? DemoViolations(input) : WorkViolations(input);
        violations.AddRange(ListenViolations(input.ListenUrls ?? []));
        return violations;
    }

    /// <summary>ADR-0019 condition 2: the host listens on the loopback interface only, demo and work alike.</summary>
    internal static IEnumerable<string> ListenViolations(IReadOnlyList<string> urls) =>
        urls.Where(url => !IsLoopback(url)).Select(url => $"the host must listen on 127.0.0.1 only; '{url}' is not loopback.");

    private static bool IsLoopback(string url)
    {
        var text = url.Trim().Replace("://*", "://wildcard", StringComparison.Ordinal).Replace("://+", "://wildcard", StringComparison.Ordinal);
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri))
        {
            return false;
        }

        return uri.IsLoopback;
    }

    private static List<string> DemoViolations(GuardInput input) =>
        input.Sources
            .Where(s => s.Kind != SignalOrigins.Fixture)
            .Select(s => $"demo allows fixture sources only; source '{s.Name}' is '{s.Kind}'.")
            .ToList();

    private static List<string> WorkViolations(GuardInput input)
    {
        var violations = input.Sources
            .Where(s => s.Kind == SignalOrigins.Fixture)
            .Select(s => $"work must not use fixture sources; source '{s.Name}' is a fixture.")
            .ToList();
        if (input.FixtureSeedFound)
        {
            violations.Add("work database contains fixture (demo seed) signals.");
        }

        violations.AddRange((input.ReadableInboxFolders ?? []).Select(folder =>
            $"other users can read the inbox folder '{folder}'; remove their access."));
        violations.AddRange(OutboundViolations(input));
        return violations;
    }

    private static IEnumerable<string> OutboundViolations(GuardInput input)
    {
        var approved = input.ApprovedEndpoints ?? [];
        foreach (var model in (input.Models ?? []).Where(m => !m.Local))
        {
            if (!model.Redacted)
            {
                yield return $"work requires the redaction layer for '{model.Role}' (endpoint '{model.Endpoint}'); set Redaction:Enabled.";
            }

            if (!approved.Contains(model.Endpoint, StringComparer.OrdinalIgnoreCase))
            {
                yield return $"endpoint '{model.Endpoint}' ({model.Role}) is not in Ai:ApprovedEndpoints of this instance.";
            }
        }
    }

    private static bool Assign(InstanceKind value, out InstanceKind kind)
    {
        kind = value;
        return true;
    }
}

internal sealed class EnvironmentGuardException(string message) : Exception(message);
