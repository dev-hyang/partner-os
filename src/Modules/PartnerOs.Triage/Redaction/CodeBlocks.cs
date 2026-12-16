using System.Text;
using System.Text.RegularExpressions;

namespace PartnerOs.Triage.Redaction;

/// <summary>
/// Replaces source code with a placeholder that keeps what the model needs: there was code, which kind, how much
/// (ADR-0018 §3). Fenced blocks, diffs, stack traces and log dumps; the prose around them is kept.
/// </summary>
internal static partial class CodeBlocks
{
    private const int MinRunLines = 3;

    /// <returns>The text with code replaced, the characters replaced and the number of blocks.</returns>
    public static (string Text, int CodeCharacters, int Blocks) Replace(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        int characters = 0, blocks = 0;
        var fenced = Fenced().Replace(text, m =>
        {
            characters += m.Length;
            blocks++;
            var lines = Lines(m.Groups["code"].Value);
            return Placeholder(m.Groups["lang"].Success && m.Groups["lang"].Length > 0 ? m.Groups["lang"].Value : "text", lines);
        });

        var (result, runCharacters, runBlocks) = ReplaceRuns(fenced);
        return (result, characters + runCharacters, blocks + runBlocks);
    }

    public static string Placeholder(string language, int lines) => $"[CODE: {language}, {lines} lines]";

    /// <summary>Unfenced diffs, stack traces and log dumps: runs of at least three lines of one kind.</summary>
    private static (string Text, int Characters, int Blocks) ReplaceRuns(string text)
    {
        var lines = text.Split('\n');
        var output = new StringBuilder(text.Length);
        int characters = 0, blocks = 0, i = 0;
        while (i < lines.Length)
        {
            var kind = Kind(lines[i]);
            var end = i;
            while (kind is not null && end + 1 < lines.Length && Kind(lines[end + 1]) == kind)
            {
                end++;
            }

            var count = end - i + 1;
            if (kind is not null && IsCode(kind, lines[i..(end + 1)]))
            {
                characters += lines[i..(end + 1)].Sum(l => l.Length + 1);
                blocks++;
                Append(output, Placeholder(kind, count));
                i = end + 1;
                continue;
            }

            // Not code: keep the whole run as prose (a bullet list looks like diff lines without a header).
            foreach (var line in lines[i..(end + 1)])
            {
                Append(output, line);
            }

            i = end + 1;
        }

        return (output.ToString(), characters, blocks);
    }

    private static bool IsCode(string kind, string[] run) => kind switch
    {
        "diff" => run.Length >= MinRunLines && run.Any(l => DiffHeader().IsMatch(l)),
        "stacktrace" => run.Length >= 2,
        _ => run.Length >= MinRunLines,
    };

    private static void Append(StringBuilder output, string line)
    {
        if (output.Length > 0)
        {
            output.Append('\n');
        }

        output.Append(line);
    }

    private static string? Kind(string line)
    {
        if (DiffLine().IsMatch(line))
        {
            return "diff";
        }

        if (TraceLine().IsMatch(line))
        {
            return "stacktrace";
        }

        return LogLine().IsMatch(line) ? "log" : null;
    }

    private static int Lines(string code) => code.Trim('\n', '\r').Split('\n').Length;

    [GeneratedRegex(@"```(?<lang>[\w+#.-]*)[^\n]*\n(?<code>[\s\S]*?)(?:```|$)")]
    private static partial Regex Fenced();

    [GeneratedRegex(@"^(?:diff --git |index [0-9a-f]+\.\.|@@ |--- |\+\+\+ |[+-](?![-+]{2}))")]
    private static partial Regex DiffLine();

    [GeneratedRegex(@"^(?:diff --git |@@ |--- |\+\+\+ )")]
    private static partial Regex DiffHeader();

    [GeneratedRegex(@"^\s*(?:at [\w.$<>`]+[.(]|File "".+"", line \d+|Traceback \(most recent call last\)|Caused by: |[\w.]+(?:Exception|Error)(?::|\b))")]
    private static partial Regex TraceLine();

    [GeneratedRegex(@"^\s*(?:\[?\d{4}-\d{2}-\d{2}[T ]\d{2}:\d{2}|\[?(?:TRACE|DEBUG|INFO|WARN|WARNING|ERROR|FATAL)\]?\s)")]
    private static partial Regex LogLine();
}
