using System.ClientModel;
using System.Text.Json;
using Anthropic.Exceptions;
using PartnerOs.Eval;

// partner-os eval (ADR-0007 §3). Exit codes: 0 = enforced gates pass, 1 = a gate failed, 2 = usage, input or API error.
var (options, usageError) = EvalOptions.Parse(args);
if (options is null)
{
    await Console.Error.WriteLineAsync(usageError);
    return 2;
}

var root = RepoRoot.Find();
try
{
    var catalog = AiSettings.Load(root, options.Settings);
    return options.Command == "models"
        ? await ModelsCommand.RunAsync(catalog, options.Probe, CancellationToken.None)
        : await S1Command.RunAsync(root, options, catalog, CancellationToken.None);
}
catch (Exception ex) when (ex is IOException or JsonException or InvalidDataException or KeyNotFoundException)
{
    await Console.Error.WriteLineAsync($"Eval input error: {ex.GetType().Name}: {ex.Message}");
    return 2;
}
catch (ClientResultException ex)
{
    // The status says what failed; the message is not echoed, it may quote request data.
    await Console.Error.WriteLineAsync($"Classifier API error: HTTP {ex.Status}. Check the endpoint's BaseUrl, the model and the key source.");
    return 2;
}
catch (InvalidOperationException ex)
{
    // The catalog, ApiKeySource and the adapters name ids, files, fields or settings, never a key or URL.
    await Console.Error.WriteLineAsync("Setup error: " + ex.Message);
    return 2;
}
catch (AnthropicException ex)
{
    // The type says what failed (auth, rate limit, server); the message is not echoed, it may quote request data.
    await Console.Error.WriteLineAsync($"Classifier API error: {ex.GetType().Name}. Check `ant auth status` or ANTHROPIC_API_KEY.");
    return 2;
}

internal static class RepoRoot
{
    public static string Find()
    {
        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "PartnerOs.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Run from inside the repository (PartnerOs.slnx not found).");
    }
}
