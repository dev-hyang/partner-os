using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PartnerOs.Triage.Classification;

namespace PartnerOs.Triage.Tests;

/// <summary>The needs_human threshold and the "too short" word count are configuration (PRD US-2, §5.6); the model still comes from the catalog.</summary>
public sealed class TriageRegistrationTests
{
    [Theory]
    [InlineData(null, null, 0.6, 8)]
    [InlineData("0.75", "10", 0.75, 10)]
    public void The_needs_human_settings_come_from_configuration_with_defaults(
        string? threshold, string? minWords, double expectedThreshold, int expectedMinWords)
    {
        var settings = new Dictionary<string, string?>
        {
            ["Triage:Classifier:NeedsHumanBelow"] = threshold,
            ["Triage:Classifier:InsufficientInfoMinWords"] = minWords,
        };

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        using var provider = new ServiceCollection().AddTriageModule(configuration).BuildServiceProvider();

        var options = provider.GetRequiredService<ClassifierOptions>();
        Assert.Equal(("fake", expectedThreshold, expectedMinWords), (options.Provider, options.NeedsHumanBelow, options.InsufficientInfoMinWords));
    }
}
