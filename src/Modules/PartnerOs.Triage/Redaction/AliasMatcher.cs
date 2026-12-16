using System.Text.RegularExpressions;

namespace PartnerOs.Triage.Redaction;

/// <summary>
/// Finds any alias of a set of named values (people, customers, projects) and says which value it belongs to.
/// Listed names and aliases match in any case, also as a segment of a dotted, slashed, snake- or kebab-case token
/// ("contoso.poll.x", "/srv/halyard/", "tokyo_imports_sync"), and the words of a multi-word name may be joined by
/// those separators (ADR-0018 §3, amended). Only first names derived from an author's handle match
/// case-sensitively ("Will" the name, not "will" the verb).
/// </summary>
internal sealed partial class AliasMatcher
{
    private readonly Dictionary<string, string> exact = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> folded = new(StringComparer.OrdinalIgnoreCase);
    private Regex? pattern;

    /// <summary>Adds the aliases of a value; an alias already taken keeps its first owner.</summary>
    /// <param name="derived">True for names guessed from a handle: one-word ones then match case-sensitively.</param>
    public void Add(string value, IEnumerable<string> aliases, bool derived = false)
    {
        foreach (var alias in aliases.Select(a => a.Trim()).Where(a => a.Length >= 3))
        {
            var target = derived && IsWord(alias) ? exact : folded;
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
        return pattern.Replace(text, m => Lookup(m.Value) is { } value ? tokenFor(value) : m.Value);
    }

    private string? Lookup(string match)
    {
        if (exact.TryGetValue(match, out var value) || folded.TryGetValue(match, out value))
        {
            return value;
        }

        // "tokyo_imports" or "wide-world" found through a joined multi-word alias.
        return folded.TryGetValue(Separators().Replace(match, " "), out value) ? value : null;
    }

    private Regex Build()
    {
        // Only letters and digits continue a word, so ".", "/", "_" and "-" separate segments.
        var alternatives = exact.Keys.Select(a => (Alias: a, Exact: true))
            .Concat(folded.Keys.Where(a => !exact.ContainsKey(a)).Select(a => (Alias: a, Exact: false)))
            .OrderByDescending(a => a.Alias.Length)
            .Select(a => a.Exact ? Regex.Escape(a.Alias) : "(?i:" + Joined(a.Alias) + ")");
        return new Regex(@"(?<![\p{L}\p{N}])(?:" + string.Join("|", alternatives) + @")(?![\p{L}\p{N}])", RegexOptions.CultureInvariant);
    }

    private static string Joined(string alias) =>
        string.Join(@"[\s._/-]+", alias.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Regex.Escape));

    [GeneratedRegex(@"[\s._/-]+", RegexOptions.CultureInvariant)]
    private static partial Regex Separators();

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
