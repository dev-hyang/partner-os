using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PartnerOs.SharedKernel;
using PartnerOs.Triage.Domain;
using PartnerOs.Triage.Persistence;

namespace PartnerOs.Triage.Redaction;

/// <summary>Where a workspace's token map and secret fingerprints are kept (ADR-0018 §4, §6).</summary>
internal interface IRedactionMapStore
{
    Task<IReadOnlyList<RedactionEntry>> LoadAsync(Guid workspaceId, CancellationToken cancellationToken);

    Task SaveAsync(Guid workspaceId, string? signalKey, IReadOnlyList<RedactionEntry> added, IReadOnlyList<SecretFinding> secrets, CancellationToken cancellationToken);
}

/// <summary>The instance database: <c>triage.redaction_map</c> and <c>triage.secret_fingerprints</c>.</summary>
internal sealed class DatabaseRedactionMapStore(IServiceScopeFactory scopes, IClock clock) : IRedactionMapStore
{
    public async Task<IReadOnlyList<RedactionEntry>> LoadAsync(Guid workspaceId, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TriageDbContext>();
        var rows = await db.RedactionMap.AsNoTracking().Where(r => r.WorkspaceId == workspaceId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.Select(r => new RedactionEntry(r.Token, Enum.Parse<RedactionKind>(r.Kind, ignoreCase: true), r.Value)).ToList();
    }

    public async Task SaveAsync(
        Guid workspaceId, string? signalKey, IReadOnlyList<RedactionEntry> added, IReadOnlyList<SecretFinding> secrets, CancellationToken cancellationToken)
    {
        if (added.Count == 0 && (secrets.Count == 0 || signalKey is null))
        {
            return;
        }

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TriageDbContext>();
        var now = clock.UtcNow;
        db.RedactionMap.AddRange(added.Select(e => new RedactionMapRecord(workspaceId, e.Token, RedactionKinds.Counter(e.Kind), e.Value, now)));
        if (signalKey is not null)
        {
            var known = await db.SecretFingerprints.Where(s => s.WorkspaceId == workspaceId && s.SignalKey == signalKey)
                .Select(s => s.Fingerprint).ToListAsync(cancellationToken).ConfigureAwait(false);
            db.SecretFingerprints.AddRange(secrets.DistinctBy(s => s.Fingerprint).Where(s => !known.Contains(s.Fingerprint))
                .Select(s => new SecretFingerprintRecord(workspaceId, signalKey, s.Kind, s.Fingerprint, now)));
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>For the eval and tests: the same behaviour without a database.</summary>
internal sealed class InMemoryRedactionMapStore : IRedactionMapStore
{
    private readonly ConcurrentDictionary<Guid, List<RedactionEntry>> maps = new();

    public ConcurrentBag<(string? SignalKey, SecretFinding Secret)> Secrets { get; } = [];

    public Task<IReadOnlyList<RedactionEntry>> LoadAsync(Guid workspaceId, CancellationToken cancellationToken)
    {
        var map = maps.GetOrAdd(workspaceId, _ => []);
        lock (map)
        {
            return Task.FromResult<IReadOnlyList<RedactionEntry>>(map.ToList());
        }
    }

    public Task SaveAsync(
        Guid workspaceId, string? signalKey, IReadOnlyList<RedactionEntry> added, IReadOnlyList<SecretFinding> secrets, CancellationToken cancellationToken)
    {
        var map = maps.GetOrAdd(workspaceId, _ => []);
        lock (map)
        {
            map.AddRange(added);
        }

        foreach (var secret in secrets)
        {
            Secrets.Add((signalKey, secret));
        }

        return Task.CompletedTask;
    }
}
