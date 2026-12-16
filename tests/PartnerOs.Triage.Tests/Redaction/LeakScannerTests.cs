using PartnerOs.Triage.Redaction;

namespace PartnerOs.Triage.Tests.Redaction;

public sealed class LeakScannerTests
{
    [Fact]
    public void A_redacted_payload_is_clean()
    {
        Assert.Empty(LeakScanner.Find("[PERSON_1] wrote [EMAIL_1] about [URL_1: INT-4]; [SECRET]; [CODE: diff, 4 lines]; 2026-12-01; score 0.8123"));
    }

    [Fact]
    public void Anything_left_is_reported_by_kind_only()
    {
        var found = LeakScanner.Find("mail ops@example.org from 10.0.0.1 with token=" + "abcdef123456");

        Assert.Equal(["email", "host", "secret"], found.Order(StringComparer.Ordinal));
        Assert.DoesNotContain(found, f => f.Contains("example", StringComparison.Ordinal));
    }
}
