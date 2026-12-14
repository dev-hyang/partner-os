using PartnerOs.Intake.Contracts;

namespace PartnerOs.Host.Environment;

internal enum InstanceKind
{
    Demo,
    Work,
}

internal sealed record ConfiguredSource(string Name, string Kind);

internal sealed record GuardInput(string? Environment, IReadOnlyList<ConfiguredSource> Sources, bool FixtureSeedFound);

/// <summary>
/// The PARTNEROS_ENV guard (ADR-0011 §5): demo runs on fixtures only, and work never sees the fixture seed.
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

        return kind == InstanceKind.Demo ? DemoViolations(input) : WorkViolations(input);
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

        return violations;
    }

    private static bool Assign(InstanceKind value, out InstanceKind kind)
    {
        kind = value;
        return true;
    }
}

internal sealed class EnvironmentGuardException(string message) : Exception(message);
