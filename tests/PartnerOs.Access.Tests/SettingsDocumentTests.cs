using PartnerOs.Access.Contracts;
using PartnerOs.Access.Settings;
using PartnerOs.Scheduling.Contracts;

namespace PartnerOs.Access.Tests;

/// <summary>The diff every version stores and what the General tab accepts (ADR-0010 §3, PRD S1 §5.6).</summary>
public sealed class SettingsDocumentTests
{
    private static readonly GeneralSettings Valid = GeneralDocument.Default(new Limits());

    [Fact]
    public void A_diff_matches_list_entries_by_id_and_names_the_changed_field()
    {
        const string before = """{"schedules":[{"id":"1","name":"A","cron":"0 8 * * *"},{"id":"2","name":"B","cron":"x"}]}""";
        const string after = """{"schedules":[{"id":"3","name":"C","cron":"y"},{"id":"1","name":"A","cron":"0 9 * * *"}]}""";

        var changes = SettingsDiff.Between(before, after).ToDictionary(c => c.Path);

        Assert.Equal(["schedules[A].cron", "schedules[B]", "schedules[C]"], changes.Keys.Order());
        Assert.Equal(("0 8 * * *", "0 9 * * *"), (changes["schedules[A].cron"].Before!.ToString(), changes["schedules[A].cron"].After!.ToString()));
        Assert.Null(changes["schedules[B]"].After);
        Assert.Null(changes["schedules[C]"].Before);
    }

    [Fact]
    public void Key_order_is_no_change_and_a_plain_list_is_one_value()
    {
        Assert.Empty(SettingsDiff.Between("""{"a":1,"b":2}""", """{"b":2,"a":1}"""));
        Assert.Equal("h.days", Assert.Single(SettingsDiff.Between("""{"h":{"days":["mon"]}}""", """{"h":{"days":["mon","tue"]}}""")).Path);
    }

    [Fact]
    public void The_general_defaults_are_valid_and_survive_a_round_trip()
    {
        Assert.Null(GeneralDocument.Problem(Valid, new Limits()));
        Assert.Equal(GeneralDocument.ToJson(Valid), GeneralDocument.ToJson(GeneralDocument.Parse(GeneralDocument.ToJson(Valid))!));
        Assert.Null(GeneralDocument.Parse("""{"name":"Demo"}"""));
        Assert.Null(GeneralDocument.Parse("""{"name":null,"timeZone":"UTC","workingHours":{"start":"09:00","end":"17:00","days":[]},"runRetentionDays":9}"""));
    }

    [Fact]
    public void An_invalid_general_field_is_named()
    {
        Assert.StartsWith("name:", Problem(Valid with { Name = " " }), StringComparison.Ordinal);
        Assert.StartsWith("timeZone:", Problem(Valid with { TimeZone = "Mars/Olympus" }), StringComparison.Ordinal);
        Assert.StartsWith("workingHours:", Problem(Valid with { WorkingHours = new WorkingHours("17:00", "09:00", ["mon"]) }), StringComparison.Ordinal);
        Assert.StartsWith("workingHours:", Problem(Valid with { WorkingHours = new WorkingHours("09:00", "17:00", ["someday"]) }), StringComparison.Ordinal);
        Assert.StartsWith("runRetentionDays:", Problem(Valid with { RunRetentionDays = 6 }), StringComparison.Ordinal);
        Assert.StartsWith("runRetentionDays:", Problem(Valid with { RunRetentionDays = 91 }), StringComparison.Ordinal);
    }

    [Fact]
    public void A_source_that_a_saved_or_restored_document_does_not_name_keeps_its_switch()
    {
        const string current = """{"sources":[{"id":"chat","enabled":false},{"id":"gone","enabled":false}]}""";
        const string wanted = """{"sources":[{"id":"email","enabled":false}]}""";
        const string merged = """{"sources":[{"id":"chat","enabled":false},{"id":"email","enabled":false},{"id":"gone","enabled":false},{"id":"mr","enabled":true}]}""";

        Assert.Equal(merged, SourcesDocument.Prepare(wanted, current, ["chat", "email", "mr"], restoring: false).Json);
        Assert.Equal(merged, SourcesDocument.Prepare(wanted, current, ["chat", "email", "mr"], restoring: true).Json);
    }

    [Theory]
    [InlineData("""{"sources":[{"id":"pager","enabled":true}]}""", "not a configured source")]
    [InlineData("""{"sources":[{"id":"chat","enabled":true},{"id":"chat","enabled":false}]}""", "once")]
    [InlineData("""{"sources":[{"id":"chat"}]}""", "missing")]
    [InlineData("""{"sources":[null]}""", "missing")]
    public void An_invalid_sources_document_is_refused(string json, string problem)
    {
        var prepared = SourcesDocument.Prepare(json, SourcesDocument.Default(["chat"]), ["chat"], restoring: false);

        Assert.Null(prepared.Json);
        Assert.Contains(problem, prepared.Problem, StringComparison.Ordinal);
    }

    private static string? Problem(GeneralSettings settings) => GeneralDocument.Problem(settings, new Limits());

    private sealed class Limits : IRunRetentionLimits
    {
        public int MinDays => 7;

        public int MaxDays => 90;
    }
}
