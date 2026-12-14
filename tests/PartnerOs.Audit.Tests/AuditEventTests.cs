using PartnerOs.Audit.Domain;
using PartnerOs.Persistence;
using PartnerOs.SharedKernel;

namespace PartnerOs.Audit.Tests;

public sealed class AuditEventTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 9, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("user:jordan.lee")]
    [InlineData("agent:triage@1.0.0")]
    [InlineData("system")]
    public void Valid_actors_are_accepted(string actor)
    {
        var evt = AuditEvent.Record(Workspaces.Default, actor, "candidate.accept", "candidate:1", 0, AuditDecision.Allow, Now);

        Assert.Equal(actor, evt.Actor);
    }

    [Theory]
    [InlineData("")]
    [InlineData("jordan")]
    [InlineData("agent:Triage")]
    [InlineData("user:")]
    public void Unknown_actor_formats_are_rejected(string actor)
    {
        Assert.Throws<ArgumentException>(() =>
            AuditEvent.Record(Workspaces.Default, actor, "x", "y", 0, AuditDecision.Deny, Now));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(4)]
    public void Levels_outside_L0_to_L3_are_rejected(short level)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            AuditEvent.Record(Workspaces.Default, "system", "x", "y", level, AuditDecision.Deny, Now));
    }

    [Fact]
    public void Decisions_are_stored_as_snake_case_text()
    {
        var converter = new SnakeCaseEnumConverter<AuditDecision>();

        Assert.Equal("needs_approval", converter.ConvertToProvider(AuditDecision.NeedsApproval));
        Assert.Equal(AuditDecision.Deny, converter.ConvertFromProvider("deny"));
    }
}
