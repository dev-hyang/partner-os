using System.Security.Cryptography;
using System.Text;

namespace PartnerOs.Triage.Redaction;

/// <summary>A token-to-value pair of a workspace's map (ADR-0018 §6). Values stay in the local database.</summary>
internal sealed record RedactionEntry(string Token, RedactionKind Kind, string Value);

/// <summary>A credential seen in outgoing text: only its fingerprint is kept (ADR-0018 §4).</summary>
internal sealed record SecretFinding(string Kind, string Fingerprint);

/// <summary>
/// One outbound call's redaction. Tokens come from the workspace's map, so the same person is the same token in the
/// signal, the candidate excerpts and every earlier call; new values get the next number of their kind.
/// </summary>
internal sealed class RedactionSession
{
    private readonly Dictionary<(RedactionKind, string), string> tokens = [];
    private readonly Dictionary<RedactionKind, int> next = [];
    private readonly AliasMatcher people = new();
    private readonly AliasMatcher customers = new();
    private readonly AliasMatcher projects = new();
    private readonly HostMatcher hosts;
    private readonly List<RedactionEntry> added = [];

    public RedactionSession(Guid workspaceId, IEnumerable<RedactionEntry> existing, RedactionLists lists)
    {
        ArgumentNullException.ThrowIfNull(existing);
        ArgumentNullException.ThrowIfNull(lists);
        WorkspaceId = workspaceId;
        foreach (var entry in existing)
        {
            Remember(entry);
            if (entry.Kind == RedactionKind.Person)
            {
                people.Add(entry.Value, AliasMatcher.PersonAliases(entry.Value), derived: true);
            }
        }

        AddNamed(people, lists.People, includeDerived: true);
        AddNamed(customers, lists.Customers, includeDerived: false);
        AddNamed(projects, lists.Projects, includeDerived: false);
        hosts = new HostMatcher(lists.Hosts, lists.Domains);
    }

    public Guid WorkspaceId { get; }

    /// <summary>Entries this session created; saved to the workspace's map afterwards.</summary>
    public IReadOnlyList<RedactionEntry> Added => added;

    public Dictionary<string, int> Counts { get; } = new(StringComparer.Ordinal);

    public List<SecretFinding> Secrets { get; } = [];

    /// <summary>The author as a person token; the author's aliases are then redacted everywhere (signatures, mentions).</summary>
    public string Author(string author)
    {
        ArgumentNullException.ThrowIfNull(author);
        var handle = AliasMatcher.PersonHandle(author);
        var aliases = AliasMatcher.PersonAliases(author).ToList();

        // A known person (configured, or seen before under another alias) keeps their token.
        var canonical = aliases.Take(2).Prepend(handle).Select(people.Owner).FirstOrDefault(o => o is not null) ?? handle;
        people.Add(canonical, aliases, derived: true);
        return Placeholder(RedactionKind.Person, canonical);
    }

    /// <summary>Redacts one piece of text; returns it with the share of characters that were code.</summary>
    public (string Text, double CodeShare) Redact(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var (result, codeCharacters, blocks) = CodeBlocks.Replace(text);
        Count(RedactionKinds.Code, blocks);
        result = RedactSecrets(result);
        result = PatternDetectors.Url().Replace(result, m => UrlToken(m.Value));
        result = PatternDetectors.Email().Replace(result, m => Placeholder(RedactionKind.Email, m.Value.ToLowerInvariant()));
        result = PatternDetectors.IpAddress().Replace(result, m => Placeholder(RedactionKind.Host, m.Value));
        result = PatternDetectors.NationalId().Replace(result, m => Placeholder(RedactionKind.Id, m.Value));
        result = PatternDetectors.CardLike().Replace(result, m => PatternDetectors.IsCard(m.Value) ? Placeholder(RedactionKind.Id, Digits(m.Value)) : m.Value);
        result = PatternDetectors.PhoneLike().Replace(result, m => PatternDetectors.IsPhone(m.Value) ? Placeholder(RedactionKind.Phone, Digits(m.Value)) : m.Value);
        result = hosts.Replace(result, host => Placeholder(RedactionKind.Host, host.ToLowerInvariant()));
        result = people.Replace(result, value => Placeholder(RedactionKind.Person, value));
        result = customers.Replace(result, value => Placeholder(RedactionKind.Customer, value));
        result = projects.Replace(result, value => Placeholder(RedactionKind.Project, value));
        return (result, text.Length == 0 ? 0 : (double)codeCharacters / text.Length);
    }

    private string RedactSecrets(string text)
    {
        foreach (var (kind, pattern) in PatternDetectors.Secrets)
        {
            text = pattern.Replace(text, m =>
            {
                Secrets.Add(new SecretFinding(kind, Fingerprint(m.Value)));
                Count(RedactionKinds.Secret, 1);
                return "[SECRET]";
            });
        }

        return text;
    }

    private string UrlToken(string url)
    {
        var token = Placeholder(RedactionKind.Url, url);
        var key = PatternDetectors.UrlKey().Match(url);
        if (!key.Success)
        {
            return token;
        }

        var value = key.Groups[1].Success ? key.Groups[1].Value : "!" + (key.Groups[2].Success ? key.Groups[2].Value : key.Groups[3].Value);
        return $"{token[..^1]}: {value}]";
    }

    private string Placeholder(RedactionKind kind, string value)
    {
        var key = (kind, Normalize(value));
        if (!tokens.TryGetValue(key, out var token))
        {
            var number = next.GetValueOrDefault(kind) + 1;
            token = RedactionKinds.Token(kind, number);
            var entry = new RedactionEntry(token, kind, value);
            Remember(entry);
            added.Add(entry);
        }

        Count(RedactionKinds.Counter(kind), 1);
        return $"[{token}]";
    }

    private void Remember(RedactionEntry entry)
    {
        tokens[(entry.Kind, Normalize(entry.Value))] = entry.Token;
        var number = int.Parse(entry.Token[(entry.Token.LastIndexOf('_') + 1)..], System.Globalization.CultureInfo.InvariantCulture);
        next[entry.Kind] = Math.Max(next.GetValueOrDefault(entry.Kind), number);
    }

    private static void AddNamed(AliasMatcher matcher, List<NamedEntry> entries, bool includeDerived)
    {
        foreach (var entry in entries.Where(e => !string.IsNullOrWhiteSpace(e.Name)))
        {
            matcher.Add(entry.Name, entry.Aliases.Prepend(entry.Name));
            if (includeDerived)
            {
                matcher.Add(entry.Name, entry.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(1), derived: true);
            }
        }
    }

    private void Count(string counter, int amount)
    {
        if (amount > 0)
        {
            Counts[counter] = Counts.GetValueOrDefault(counter) + amount;
        }
    }

    private static string Normalize(string value) => value.Trim().ToLowerInvariant();

    private static string Digits(string value) => new(value.Where(char.IsAsciiDigit).ToArray());

    internal static string Fingerprint(string value) =>
        "sha256:" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)))[..16];
}
