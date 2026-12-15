using System.ClientModel;
using System.Diagnostics;
using Anthropic.Exceptions;
using Microsoft.Extensions.AI;
using PartnerOs.SharedKernel.Ai;
using PartnerOs.Triage.Classification;

namespace PartnerOs.Eval;

/// <summary>
/// <c>eval models</c>: lists the catalog (ADR-0016 §5); with <c>--probe</c>, sends one tiny request to each enabled,
/// configured chat model to show which ones answer today. Prints ids and statuses only, never a URL, key or reply.
/// </summary>
internal static class ModelsCommand
{
    public static async Task<int> RunAsync(ModelCatalogOptions catalog, bool probe, CancellationToken ct)
    {
        Console.WriteLine("| Model | Endpoint | Capabilities | Roles | Status |" + (probe ? " Probe |" : ""));
        Console.WriteLine("|---|---|---|---|---|" + (probe ? "---|" : ""));
        foreach (var (id, model) in catalog.Models.OrderBy(m => m.Key, StringComparer.Ordinal))
        {
            var endpoint = catalog.Endpoints.GetValueOrDefault(model.Endpoint);
            var status = Status(model, endpoint);
            var row = $"| {id} | {model.Endpoint} ({endpoint?.Kind ?? "missing"}) | {string.Join(", ", model.Capabilities)} | "
                + $"{string.Join(", ", ModelCatalog.RolesOf(catalog, id))} | {status} |";
            if (probe)
            {
                var probed = status == "ready" && endpoint?.Kind is "claude" or "openai-compatible";
                row += $" {(probed ? await ProbeAsync(catalog, id, model, ct) : "—")} |";
            }

            Console.WriteLine(row);
        }

        return 0;
    }

    internal static string Status(AiModel model, AiEndpoint? endpoint) => (model, endpoint) switch
    {
        ({ Enabled: false }, _) => "disabled",
        (_, null) => "unknown endpoint",
        (_, { } e) when !ModelCatalog.IsConfigured(e) => "no base URL",
        _ => "ready",
    };

    private static async Task<string> ProbeAsync(ModelCatalogOptions catalog, string id, AiModel model, CancellationToken ct)
    {
        if (!model.Capabilities.Contains(ModelCapabilities.Chat, StringComparer.OrdinalIgnoreCase))
        {
            return "not probed (no chat)";
        }

        var watch = Stopwatch.StartNew();
        try
        {
            var settings = ClassifierModel.Options(catalog, id);
            using var client = ClassifierModel.Client(settings);
            await client.GetResponseAsync("Reply with the single word OK.", new ChatOptions { MaxOutputTokens = 64 }, ct);
            return $"ok, {watch.Elapsed.TotalSeconds:0.0}s";
        }
        catch (ClientResultException ex)
        {
            return $"HTTP {ex.Status}";
        }
        catch (AnthropicException ex)
        {
            return ex.GetType().Name;
        }
        catch (InvalidOperationException ex)
        {
            return "setup: " + ex.Message;
        }
    }
}
