using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PartnerOs.Host.Environment;
using PartnerOs.Host.Startup;

namespace PartnerOs.Host.Tests;

/// <summary>The local model settings in the host (CR-012 §3): over the committed file, under everything set for this run.</summary>
public sealed class LocalAiSettingsTests : IDisposable
{
    private const string Classifier = "Ai:Roles:classifier";
    private const string Url = "Ai:Endpoints:gateway:BaseUrl";
    private readonly string _folder = Directory.CreateTempSubdirectory("partneros-ai-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void The_local_file_overrides_the_committed_settings_and_keeps_the_rest()
    {
        using var configuration = Load(Write("ai.json", """{"Ai":{"Endpoints":{"gateway":{"BaseUrl":"https://gateway.example/v1"}},"Roles":{"classifier":"local"}}}"""));

        Assert.Equal("local", configuration[Classifier]);
        Assert.Equal("https://gateway.example/v1", configuration[Url]);
        Assert.Equal("committed", configuration["Ai:Roles:embedding"]);
    }

    [Fact]
    public void Settings_for_this_run_still_win_over_the_local_file()
    {
        using var configuration = Load(Write("ai.json", """{"Ai":{"Roles":{"classifier":"local"}}}"""), (Classifier, "this-run"));

        Assert.Equal("this-run", configuration[Classifier]);
    }

    [Fact]
    public void None_keeps_the_committed_settings()
    {
        using var configuration = Load(LocalAiSettings.None);

        Assert.Equal("committed", configuration[Classifier]);
    }

    [Fact]
    public void A_named_file_that_is_missing_stops_the_start()
    {
        Assert.Throws<FileNotFoundException>(() => Load(Path.Combine(_folder, "missing.json")));
    }

    [Fact]
    public async Task The_real_host_loads_the_file()
    {
        var file = Write("ai.json", """{"Ai":{"Endpoints":{"gateway":{"BaseUrl":"https://gateway.example/v1"}}}}""");
        await using var factory = new HostFactory(new() { [EnvironmentGuard.VariableName] = "demo" }, aiSettings: file);

        var configuration = factory.Services.GetRequiredService<IConfiguration>();

        Assert.Equal("https://gateway.example/v1", configuration[Url]);
        Assert.Equal("fake-classifier-v1", configuration[Classifier]);
    }

    /// <summary>The host's order: appsettings.json first, then what this run sets (environment, command line).</summary>
    private ConfigurationManager Load(string localFile, params (string Key, string Value)[] run)
    {
        var configuration = new ConfigurationManager();
        configuration.AddJsonFile(Write("appsettings.json", """{"Ai":{"Roles":{"classifier":"committed","embedding":"committed"}}}"""));
        configuration.AddInMemoryCollection(run.ToDictionary(r => r.Key, r => (string?)r.Value));
        configuration.AddInMemoryCollection(new Dictionary<string, string?> { [LocalAiSettings.VariableName] = localFile });
        configuration.AddLocalAiSettings();
        return configuration;
    }

    private string Write(string name, string json)
    {
        var path = Path.Combine(_folder, name);
        File.WriteAllText(path, json);
        return path;
    }
}
