using PartnerOs.Triage.Redaction;

namespace PartnerOs.Triage.Tests.Redaction;

/// <summary>ADR-0018 §2–§4: typed tokens, consistent per workspace, secrets without a mapping.</summary>
public sealed class RedactionSessionTests
{
    private static readonly Guid Workspace = Guid.NewGuid();

    private static RedactionLists Lists() => new()
    {
        People = [new NamedEntry { Name = "Priya Raman", Aliases = ["praman"] }],
        Customers = [new NamedEntry { Name = "Northwind Clinics", Aliases = ["Northwind"] }],
        Projects = [new NamedEntry { Name = "Bluefin" }],
        Hosts = ["build-07"],
        Domains = ["corp.example"],
    };

    private static RedactionSession Session(params RedactionEntry[] existing) => new(Workspace, existing, Lists());

    [Fact]
    public void The_same_value_gets_the_same_token_and_a_new_value_the_next_number()
    {
        var session = Session();

        var (text, _) = session.Redact("Mail ops@example.org, then ops@example.org again, or help@example.org.");

        Assert.Equal("Mail [EMAIL_1], then [EMAIL_1] again, or [EMAIL_2].", text);
        Assert.Equal(3, session.Counts["email"]);
        Assert.Equal(2, session.Added.Count);
    }

    [Theory]
    [InlineData("set northwind.poll.maxBatchSize to 500", "set [CUSTOMER_1].poll.maxBatchSize to 500")]
    [InlineData("see /srv/bluefin/build-07/allowlist.yaml", "see /srv/[PROJECT_1]/[HOST_1]/allowlist.yaml")]
    [InlineData("the northwind_clinics_sync job and NORTHWIND-CLINICS", "the [CUSTOMER_1]_sync job and [CUSTOMER_1]")]
    [InlineData("build-07.queue.depth and app.build-07.corp.example.timeout", "[HOST_1].queue.depth and [HOST_2].timeout")]
    [InlineData("praman_backup and bluefin2 stay", "[PERSON_1]_backup and bluefin2 stay")]
    public void Listed_names_are_found_in_any_case_and_inside_tokens(string text, string expected)
    {
        // ADR-0018 §3 (amended): a segment is replaced in place, so a shared token stays shared.
        Assert.Equal(expected, Session().Redact(text).Text);
    }

    [Fact]
    public void A_first_name_guessed_from_a_handle_stays_case_sensitive()
    {
        var session = Session();
        session.Author("will.turner@example.org");

        Assert.Equal("[PERSON_1] said we will ship; [PERSON_1] agrees", session.Redact("Will said we will ship; will.turner agrees").Text);
    }

    [Fact]
    public void A_shared_token_redacts_to_the_same_text_in_two_signals_of_the_workspace()
    {
        var first = Session();
        var masked = first.Redact("raise northwind.poll.maxBatchSize").Text;
        var second = Session([.. first.Added]);

        Assert.Equal(masked, second.Redact("raise Northwind.poll.maxBatchSize").Text);
    }

    [Fact]
    public void Tokens_continue_from_the_workspace_map()
    {
        var session = Session(new RedactionEntry("EMAIL_4", RedactionKind.Email, "ops@example.org"));

        Assert.Equal("[EMAIL_4] and [EMAIL_5]", session.Redact("ops@example.org and new@example.org").Text);
    }

    [Fact]
    public void Configured_lists_become_typed_tokens()
    {
        var session = Session();

        var (text, _) = session.Redact("Priya says Northwind Clinics wants Bluefin on build-07 and api.corp.example.");

        Assert.Equal("[PERSON_1] says [CUSTOMER_1] wants [PROJECT_1] on [HOST_1] and [HOST_2].", text);
    }

    [Fact]
    public void One_word_names_match_only_as_names()
    {
        var session = Session();

        session.Author("will.chen");

        Assert.Equal("[PERSON_1] said it will ship.", session.Redact("Will said it will ship.").Text);
    }

    [Fact]
    public void The_author_is_a_person_token_shared_with_their_signature_and_known_aliases()
    {
        var session = Session();

        Assert.Equal("[PERSON_1]", session.Author("sam.ortiz@example.org"));
        Assert.Equal("[PERSON_1]", session.Author("sam.ortiz"));
        Assert.Equal("[PERSON_2]", session.Author("praman"));
        Assert.Equal("Thanks, [PERSON_1] ([PERSON_1])", session.Redact("Thanks, Sam Ortiz (Sam)").Text);
    }

    [Fact]
    public void A_role_mailbox_author_leaves_ordinary_words_alone()
    {
        var session = Session();

        Assert.Equal("[PERSON_1]", session.Author("support@example.org"));
        Assert.Equal("Support says the product team agrees.", session.Redact("Support says the product team agrees.").Text);
    }

    [Fact]
    public void A_person_seen_before_keeps_their_token_in_a_later_call()
    {
        var first = Session();
        first.Author("sam.ortiz");
        var second = Session([.. first.Added]);

        Assert.Equal("ping [PERSON_1]", second.Redact("ping Sam Ortiz").Text);
    }

    [Fact]
    public void Secrets_become_SECRET_with_a_fingerprint_and_no_mapping()
    {
        var session = Session();
        var key = "sk" + "-test-" + new string('a', 24);
        var pair = "pass" + "word=" + "hunter2hunter2";

        var (text, _) = session.Redact($"use {key} and {pair}");

        Assert.Equal("use [SECRET] and [SECRET]", text);
        Assert.Equal(2, session.Secrets.Count);
        Assert.All(session.Secrets, s => Assert.StartsWith("sha256:", s.Fingerprint, StringComparison.Ordinal));
        Assert.DoesNotContain(session.Added, e => e.Value.Contains("hunter2", StringComparison.Ordinal));
        Assert.DoesNotContain(session.Secrets, s => s.Fingerprint.Contains("hunter2", StringComparison.Ordinal));
    }

    [Fact]
    public void A_url_keeps_its_issue_or_merge_request_key()
    {
        var session = Session();

        var (text, _) = session.Redact("see https://tracker.example.org/browse/INT-104 and https://git.example.org/app/-/merge_requests/17");

        Assert.Equal("see [URL_1: INT-104] and [URL_2: !17]", text);
    }

    [Theory]
    [InlineData("call +1 (555) 010-2233 today", "call [PHONE_1] today")]
    [InlineData("card 4111 1111 1111 1111 failed", "card [ID_1] failed")]
    [InlineData("ssn 123-45-6789", "ssn [ID_1]")]
    [InlineData("from 10.20.30.40", "from [HOST_1]")]
    [InlineData("released 2026-12-01, version 2.14.0, order 1234567890123", "released 2026-12-01, version 2.14.0, order 1234567890123")]
    public void Patterns_redact_values_and_leave_look_alikes(string input, string expected)
    {
        Assert.Equal(expected, Session().Redact(input).Text);
    }

    [Fact]
    public void Code_is_replaced_and_its_share_reported()
    {
        var code = "```csharp\nvar a = 1;\nvar b = 2;\n```";

        var (text, share) = Session().Redact("Fails here:\n" + code);

        Assert.Equal("Fails here:\n[CODE: csharp, 2 lines]", text);
        Assert.True(share > 0.5);
    }
}
