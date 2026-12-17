using PartnerOs.Host.Environment;

namespace PartnerOs.Host.Tests;

/// <summary>ADR-0019 condition 2: the host listens on the loopback interface only.</summary>
public sealed class ListenGuardTests
{
    [Theory]
    [InlineData("http://127.0.0.1:5080")]
    [InlineData("http://localhost:5080")]
    [InlineData("http://[::1]:5080")]
    public void Loopback_urls_start(string url)
    {
        Assert.Empty(EnvironmentGuard.Violations(new GuardInput("work", [], false, ListenUrls: [url])));
    }

    [Theory]
    [InlineData("http://0.0.0.0:5080")]
    [InlineData("http://*:5080")]
    [InlineData("http://+:5080")]
    [InlineData("http://192.168.1.20:5080")]
    [InlineData("http://partner-os.example:5080")]
    public void Any_other_interface_refuses_to_start(string url)
    {
        Assert.Contains(EnvironmentGuard.Violations(new GuardInput("work", [], false, ListenUrls: [url])), v => v.Contains("127.0.0.1", StringComparison.Ordinal));
        Assert.NotEmpty(EnvironmentGuard.Violations(new GuardInput("demo", [], false, ListenUrls: [url])));
    }
}
