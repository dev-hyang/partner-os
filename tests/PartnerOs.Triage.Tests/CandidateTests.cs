using PartnerOs.SharedKernel;
using PartnerOs.Triage.Domain;

namespace PartnerOs.Triage.Tests;

public sealed class CandidateTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Open_groups_distinct_signals_in_the_open_state()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();

        var candidate = Candidate.Open(Workspaces.Default, [a, b, a], Now);

        Assert.Equal(CandidateState.Open, candidate.State);
        Assert.Equal([a, b], candidate.SignalIds);
        Assert.False(candidate.NeedsHuman);
        Assert.Equal(Now, candidate.CreatedAt);
    }

    [Fact]
    public void Open_without_signals_is_rejected()
    {
        Assert.Throws<ArgumentException>(() => Candidate.Open(Workspaces.Default, [], Now));
    }

    [Fact]
    public void Linking_the_same_signal_twice_changes_nothing()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var candidate = Candidate.Open(Workspaces.Default, [first], Now);

        candidate.LinkSignal(second, Now.AddMinutes(1));
        candidate.LinkSignal(second, Now.AddMinutes(2));

        Assert.Equal([first, second], candidate.SignalIds);
        Assert.Equal(Now.AddMinutes(1), candidate.UpdatedAt);
    }
}
