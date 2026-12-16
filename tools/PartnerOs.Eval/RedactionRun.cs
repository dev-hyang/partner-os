using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using PartnerOs.Triage.Redaction;

namespace PartnerOs.Eval;

/// <summary>
/// ADR-0018 in the eval: the same redaction layer the demo instance uses (lists from appsettings.demo.json), a
/// recorder under it that keeps exactly what would leave the device, and the leak check over those payloads.
/// </summary>
internal sealed class RedactionRun
{
    private readonly RecordingChatClient recorder;

    private RedactionRun(IChatClient client, RecordingChatClient recorder, bool enabled)
    {
        Client = client;
        this.recorder = recorder;
        Enabled = enabled;
    }

    public IChatClient Client { get; }

    public bool Enabled { get; }

    /// <param name="enabled">False measures the classifier without redaction (the on/off comparison).</param>
    public static RedactionRun Wrap(string repoRoot, IChatClient provider, bool enabled)
    {
        var recorder = new RecordingChatClient(provider);
        if (!enabled)
        {
            return new RedactionRun(recorder, recorder, enabled: false);
        }

        var options = new RedactionOptions();
        new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(repoRoot, "src", "PartnerOs.Host", "appsettings.demo.json"), optional: false)
            .Build()
            .GetSection(RedactionOptions.Section)
            .Bind(options);
        var redactor = new OutboundRedactor(new InMemoryRedactionMapStore(), options);
        return new RedactionRun(new RedactingChatClient(recorder, redactor, "eval"), recorder, enabled: true);
    }

    /// <summary>
    /// Seeded values (eval/scenarios/s1/seeded-pii.json) found in any outgoing payload. Enforced at 0 with redaction
    /// on (ADR-0018 §9); with it off the count only shows what the layer removes.
    /// </summary>
    public Metric Leaks(string seededFile)
    {
        var seeded = JsonSerializer.Deserialize<SeededValues>(File.ReadAllText(seededFile), EvalReport.Json)!;
        var payloads = recorder.Payloads.ToList();
        var leaked = seeded.Values
            .Where(v => payloads.Any(p => p.Contains(v.Value, StringComparison.OrdinalIgnoreCase)))
            .Select(v => $"{v.Kind}:{v.Case}")
            .ToList();
        var note = $"{seeded.Values.Count} seeded values, {payloads.Count} payloads"
            + (leaked.Count > 0 ? "; leaked " + string.Join(", ", leaked.Distinct()) : "; none leaked")
            + (Enabled ? string.Empty : "; redaction off: information only");
        return new Metric("redaction_leaks", leaked.Count, 0, Enabled ? GateMode.Enforced : GateMode.Information, note, LowerIsBetter: true);
    }

    internal sealed record SeededValues(IReadOnlyList<SeededValue> Values);

    /// <param name="Case">The golden case it comes from, or "all" for values seen across the set.</param>
    internal sealed record SeededValue(string Kind, string Value, string Case);
}

/// <summary>Keeps the text of every request that reaches the provider client: instructions and messages.</summary>
internal sealed class RecordingChatClient(IChatClient inner) : DelegatingChatClient(inner)
{
    public ConcurrentQueue<string> Payloads { get; } = new();

    public override Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var list = messages.ToList();
        Payloads.Enqueue(string.Join("\n", list.Select(m => m.Text).Prepend(options?.Instructions ?? string.Empty)));
        return base.GetResponseAsync(list, options, cancellationToken);
    }
}
