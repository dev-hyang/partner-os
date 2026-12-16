using System.Text.RegularExpressions;

namespace PartnerOs.Triage.Redaction;

/// <summary>
/// Finds any alias of a set of named values (people, customers, projects) and says which value it belongs to.
/// One-word aliases match case-sensitively ("Will" the name, not "will" the verb); handles and multi-word names
/// match in any case.
/// </summary>
internal sealed class AliasMatcher
{
    private readonly Dictionary<string, string> exact = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> folded = new(StringComparer.OrdinalIgnoreCase);
    private Regex? pattern;

    /// <summary>Adds the aliases of a value; an alias already taken keeps its first owner.</summary>
    public void Add(string value, IEnumerable<string> aliases)
    {
        foreach (var alias in aliases.Select(a => a.Trim()).Where(a => a.Length >= 3))
        {
            var target = IsWord(alias) ? exact : folded;
            if (target.TryAdd(alias, value))
            {
                pattern = null;
            }
        }
    }

    /// <summary>The value that already owns this alias, if any.</summary>
    public string? Owner(string alias) =>
        exact.TryGetValue(alias, out var value) || folded.TryGetValue(alias, out value) ? value : null;

    public string Replace(string text, Func<string, string> tokenFor)
    {
        if (exact.Count + folded.Count == 0)
        {
            return text;
        }

        pattern ??= Build();
        return pattern.Replace(text, m =>
            exact.TryGetValue(m.Value, out var value) || folded.TryGetValue(m.Value, out value) ? tokenFor(value) : m.Value);
    }

    private Regex Build()
    {
        var alternatives = exact.Keys.Concat(folded.Keys)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(a => a.Length)
            .Select(a => IsWord(a) ? Regex.Escape(a) : "(?i:" + Regex.Escape(a) + ")");
        return new Regex(@"(?<![\w.-])(?:" + string.Join("|", alternatives) + @")(?![\w-]|\.\w)", RegexOptions.CultureInvariant);
    }

    private static bool IsWord(string alias) => alias.All(char.IsLetter);

    /// <summary>The canonical form of an author: the handle, the local part of an address, without "(external)".</summary>
    public static string PersonHandle(string value)
    {
        var handle = value.Split('(')[0].Trim();
        var at = handle.IndexOf('@', StringComparison.Ordinal);
        return (at > 0 ? handle[..at] : handle).ToLowerInvariant();
    }

    /// <summary>
    /// Aliases for a person seen as an author. A handle of two or more parts gives the handle, "First Last" and the
    /// first name ("sam.ortiz" → "Sam Ortiz", "Sam"). A one-word handle gives no aliases: it is usually a role
    /// mailbox ("ops", "support"), and its words must stay words. A handle with digits or dashes is kept as it is.
    /// </summary>
    public static IEnumerable<string> PersonAliases(string value)
    {
        var handle = PersonHandle(value);
        var parts = handle.Split('.', '_', ' ').Where(p => p.Length > 0).ToArray();
        if (parts.Length < 2)
        {
            if (!handle.All(char.IsLetter))
            {
                yield return handle;
            }

            yield break;
        }

        yield return handle;
        if (!parts.All(p => p.All(char.IsLetter)))
        {
            yield break;
        }

        var names = parts.Select(p => char.ToUpperInvariant(p[0]) + p[1..]).ToArray();
        yield return string.Join(' ', names);
        yield return names[0];
    }
}
