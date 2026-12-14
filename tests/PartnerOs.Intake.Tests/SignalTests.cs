using PartnerOs.Intake.Contracts;
using PartnerOs.Intake.Domain;
using PartnerOs.SharedKernel;

namespace PartnerOs.Intake.Tests;

public sealed class SignalTests
{
    [Fact]
    public void From_copies_provenance_and_keeps_the_untrusted_flag()
    {
        var at = new DateTimeOffset(2026, 12, 7, 15, 12, 0, TimeSpan.Zero);
        var provenance = new SourceProvenance("email", "e01", "1", new Uri("fixture://email/e01"), at, SignalOrigins.Fixture);
        var normalized = new NormalizedSignal(provenance, "a@example.com", at, new string('x', 600), "body", new Dictionary<string, string> { ["k"] = "v" });

        var signal = Signal.From(normalized, Workspaces.Default);

        Assert.Equal(Workspaces.Default, signal.WorkspaceId);
        Assert.Equal(("email", "e01", "1", "fixture"), (signal.Source, signal.SourceId, signal.Version, signal.Origin));
        Assert.Equal("fixture://email/e01", signal.Url);
        Assert.True(signal.Untrusted);
        Assert.Null(signal.FilterDecision);
        Assert.Equal(Signal.MaxTitleLength, signal.Title.Length);
        Assert.Equal("v", signal.Attributes["k"]);
    }
}
