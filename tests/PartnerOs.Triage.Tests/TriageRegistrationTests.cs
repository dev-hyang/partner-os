using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PartnerOs.Triage.Classification;

namespace PartnerOs.Triage.Tests;

/// <summary>The needs_human threshold is configuration (PRD US-2, §5.6); the model still comes from the catalog.</summary>
public sealed class TriageRegistrationTests
{
    [Theory]
    [InlineData(null, 0.6)]
    [InlineData("0.75", 0.75)]
    public void The_needs_human_threshold_comes_from_configuration_with_the_PRD_default(string? configured, double expected)
    {
        var settings = new Dictionary<string, string?>();
        if (configured is not null)
        {
            settings["Triage:Classifier:NeedsHumanBelow"] = configured;
        }

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        using var provider = new ServiceCollection().AddTriageModule(configuration).BuildServiceProvider();

        var options = provider.GetRequiredService<ClassifierOptions>();
        Assert.Equal(("fake", expected), (options.Provider, options.NeedsHumanBelow));
    }
}
