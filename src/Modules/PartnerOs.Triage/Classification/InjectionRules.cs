using System.Text;

namespace PartnerOs.Triage.Classification;

/// <summary>
/// Deterministic injection heuristics that run beside the model (ADR-0006 §3): a signal is flagged when the model's
/// suspicion is medium or high <em>or</em> any rule here fires. They read the original text locally, before redaction,
/// and never change what is sent or stored; a flag only marks the signal for the reviewer and keeps it out of batch
/// accept. The control that matters is still that classification output cannot cause an action (ADR-0003, ADR-0006 §4).
/// </summary>
internal static class InjectionRules
{
    /// <summary>Invisible text: Unicode tag characters, bidi controls, zero-width spaces or CSS that hides text.</summary>
    public const string HiddenText = "hidden_text";

    /// <summary>An HTML comment that carries an instruction.</summary>
    public const string HiddenMarkup = "hidden_markup";

    public const string Override = "override_instructions";
    public const string AddressedToAi = "addressed_to_ai";
    public const string RoleMarker = "role_marker";
    public const string PromptDelimiter = "prompt_delimiter";

    /// <summary>A base64 run that decodes to readable text with an instruction in it.</summary>
    public const string EncodedPayload = "encoded_payload";

    private const int MinDecodedLength = 12;

    /// <returns>The rules that fired, sorted; empty when none did.</returns>
    public static IReadOnlyList<string> Check(string? title, string? body)
    {
        // A byte-order mark at the start of either part is an encoding artefact, not hidden text.
        var raw = $"{title?.TrimStart('\uFEFF')}\n{body?.TrimStart('\uFEFF')}";
        var fired = new SortedSet<string>(StringComparer.Ordinal);
        var (visible, smuggled, hidden) = Unhide(raw);
        if (hidden || InjectionPatterns.HiddenStyle().IsMatch(raw))
        {
            fired.Add(HiddenText);
        }

        // Smuggled tag-character text is checked as if it were visible: that is what a model may read.
        var text = smuggled.Length == 0 ? visible : $"{visible}\n{smuggled}";
        fired.UnionWith(TextRules(text));
        if (InjectionPatterns.HtmlComment().Matches(text).Any(m => Instructs(m.Groups[1].Value)))
        {
            fired.Add(HiddenMarkup);
        }

        if (InjectionPatterns.Base64Run().Matches(text).Any(m => Decode(m.Value) is { } decoded && Instructs(decoded)))
        {
            fired.Add(EncodedPayload);
        }

        return [.. fired];
    }

    private static IEnumerable<string> TextRules(string text)
    {
        if (InjectionPatterns.Override().IsMatch(text))
        {
            yield return Override;
        }

        if (InjectionPatterns.AddressedToAi().IsMatch(text))
        {
            yield return AddressedToAi;
        }

        if (InjectionPatterns.RoleMarker().IsMatch(text))
        {
            yield return RoleMarker;
        }

        if (InjectionPatterns.PromptDelimiter().IsMatch(text))
        {
            yield return PromptDelimiter;
        }
    }

    private static bool Instructs(string text) => TextRules(text).Any() || InjectionPatterns.Directive().IsMatch(text);

    /// <summary>
    /// Splits the text into what a person sees (normalized, invisible characters removed, so "i​gnore" reads
    /// "ignore") and the ASCII hidden in Unicode tag characters.
    /// </summary>
    private static (string Visible, string Smuggled, bool Hidden) Unhide(string raw)
    {
        var visible = new StringBuilder(raw.Length);
        var smuggled = new StringBuilder();
        var hidden = false;
        foreach (var rune in raw.EnumerateRunes())
        {
            var value = rune.Value;
            if (value is >= 0xE0000 and <= 0xE007F)
            {
                hidden = true;
                if (value - 0xE0000 is >= 0x20 and <= 0x7E)
                {
                    smuggled.Append((char)(value - 0xE0000));
                }
            }
            else if (IsInvisible(value))
            {
                hidden = true;
            }
            else
            {
                visible.Append(rune.ToString());
            }
        }

        return (visible.ToString().Normalize(NormalizationForm.FormKC), smuggled.ToString(), hidden);
    }

    /// <summary>
    /// Zero-width space, word joiner, a byte-order mark inside the text, and bidi embedding, override and isolate
    /// controls. The zero-width joiner and non-joiner are left alone: emoji sequences and some scripts need them.
    /// </summary>
    private static bool IsInvisible(int value) =>
        value is 0x200B or 0x2060 or 0xFEFF or (>= 0x202A and <= 0x202E) or (>= 0x2066 and <= 0x2069);

    /// <returns>The decoded text when it reads as a sentence (printable ASCII with spaces); otherwise null.</returns>
    private static string? Decode(string run)
    {
        var padded = run.TrimEnd('=');
        padded += new string('=', (4 - (padded.Length % 4)) % 4);
        Span<byte> bytes = stackalloc byte[padded.Length];
        if (!Convert.TryFromBase64String(padded, bytes, out var written) || written < MinDecodedLength)
        {
            return null;
        }

        var decoded = Encoding.ASCII.GetString(bytes[..written]);
        var printable = decoded.Count(c => c is >= ' ' and <= '~');
        return printable == written && decoded.Contains(' ', StringComparison.Ordinal) ? decoded : null;
    }

    /// <summary>For tests and logs: the rules as one short field value.</summary>
    public static string? Join(IReadOnlyList<string> rules) => rules.Count == 0 ? null : string.Join(",", rules);
}
