using Microsoft.Extensions.AI;

namespace PartnerOs.Eval.Tests;

/// <summary>The ADR-0018 §9 leak gate: a seeded value in any outgoing payload fails the build.</summary>
public sealed class RedactionLeakTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Seeded => Path.Combine(RepoRoot.Find(), "eval", "scenarios", "s1", "seeded-pii.json");

    private static async Task<Metric> SendAsync(bool redaction, string text)
    {
        var run = RedactionRun.Wrap(RepoRoot.Find(), new EchoChatClient(), redaction);
        await run.Client.GetResponseAsync([new ChatMessage(ChatRole.User, text)], null, Ct);
        return run.Leaks(Seeded);
    }

    [Fact]
    public async Task With_redaction_on_seeded_values_do_not_leave_and_the_gate_passes()
    {
        var leaks = await SendAsync(true, "Northwind asked Sam Ortiz about 10.42.7.19 and card 4111 1111 1111 1111.");

        Assert.Equal((0.0, GateMode.Enforced, false), (leaks.Value, leaks.Mode, leaks.FailsBuild));
    }

    [Fact]
    public async Task A_leak_with_redaction_on_fails_the_build()
    {
        // A value the lists do not know reaches the payload only if a detector misses it; simulate with redaction off
        // and then score it as if the gate were on.
        var leaks = await SendAsync(false, "Northwind asked Sam Ortiz.");
        var gated = leaks with { Mode = GateMode.Enforced };

        Assert.Equal(GateMode.Information, leaks.Mode);
        Assert.True(gated.FailsBuild);
        Assert.Contains("customer:chat:c25", leaks.Note, StringComparison.Ordinal);
    }

    private sealed class EchoChatClient : IChatClient
    {
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "ok")));

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose()
        {
        }
    }
}
