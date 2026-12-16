using PartnerOs.Triage.Redaction;

namespace PartnerOs.Triage.Tests.Redaction;

public sealed class CodeBlocksTests
{
    [Fact]
    public void A_diff_with_a_header_is_code()
    {
        var text = "Patch:\ndiff --git a/x.cs b/x.cs\n@@ -1,2 +1,2 @@\n-old\n+new\nThanks";

        Assert.Equal("Patch:\n[CODE: diff, 4 lines]\nThanks", CodeBlocks.Replace(text).Text);
    }

    [Fact]
    public void A_bullet_list_is_not_a_diff()
    {
        var text = "Steps:\n- open the form\n- press save\n- see the error";

        Assert.Equal(text, CodeBlocks.Replace(text).Text);
    }

    [Fact]
    public void Stack_traces_and_log_dumps_are_code()
    {
        var trace = "Crash:\nSystem.NullReferenceException: boom\n   at App.Save(Order o)\n   at App.Run()";
        var log = "2026-12-01 10:00:01 INFO start\n2026-12-01 10:00:02 WARN slow\n2026-12-01 10:00:03 ERROR fail";

        Assert.Equal("Crash:\n[CODE: stacktrace, 3 lines]", CodeBlocks.Replace(trace).Text);
        Assert.Equal("[CODE: log, 3 lines]", CodeBlocks.Replace(log).Text);
    }

    [Fact]
    public void An_unterminated_fence_runs_to_the_end()
    {
        var (text, characters, blocks) = CodeBlocks.Replace("see\n```\nselect 1;\nselect 2;");

        Assert.Equal("see\n[CODE: text, 2 lines]", text);
        Assert.Equal(1, blocks);
        Assert.True(characters > 10);
    }
}
