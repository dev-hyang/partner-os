using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using PartnerOs.SharedKernel;
using PartnerOs.Triage.Domain;
using PartnerOs.Triage.Persistence;

namespace PartnerOs.Triage.Api;

/// <summary>
/// Previewed batch accept (ADR-0019 §6, condition 4). The preview signs the ids and versions it shows; the accept
/// takes only items from a valid token, re-checks every rule on fresh data and skips, never accepts, what changed.
/// </summary>
internal sealed class BatchAccept(
    TriageDbContext db, QueueReader reader, CandidateActions actions, BatchThresholds thresholds, IClock clock, IDataProtectionProvider protection)
{
    /// <summary>How many open Candidates one preview looks at, in queue order.</summary>
    private const int Scan = 200;
    private static readonly TimeSpan TokenLifetime = TimeSpan.FromMinutes(10);

    public async Task<BatchPreview> PreviewAsync(ActionContext context, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var open = await QueueReader.InState(db.Candidates.AsNoTracking().Where(c => c.WorkspaceId == context.WorkspaceId), CandidateState.Open, now)
            .OrderByDescending(c => c.UrgencyRank).ThenByDescending(c => c.UpdatedAt).ThenByDescending(c => c.Id)
            .Take(Scan).ToListAsync(ct).ConfigureAwait(false);
        var facts = await FactsAsync(open, ct).ConfigureAwait(false);
        var chosen = new List<Candidate>();
        var excluded = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var fact in facts)
        {
            var reason = BatchRules.Exclusion(fact, thresholds, now) ?? (chosen.Count >= BatchRules.MaxItems ? "over the batch limit of 20" : null);
            if (reason is null)
            {
                chosen.Add(fact.Candidate);
            }
            else
            {
                excluded[reason] = excluded.GetValueOrDefault(reason) + 1;
            }
        }

        var items = await reader.ItemsAsync(context.WorkspaceId, chosen, ct).ConfigureAwait(false);
        var token = Protector().Protect(JsonSerializer.Serialize(new Ticket(context.WorkspaceId, context.UserId, chosen.Select(c => new BatchItem(c.Id, c.Version)).ToList())), TokenLifetime);
        return new BatchPreview(items, token, excluded);
    }

    /// <summary>Null when the token or the items are not acceptable (the caller answers 400).</summary>
    public async Task<BatchResult?> AcceptAsync(ActionContext context, BatchAcceptRequest request, CancellationToken ct)
    {
        if (Read(request.Token) is not { } ticket || ticket.WorkspaceId != context.WorkspaceId || ticket.UserId != context.UserId
            || request.Items is not { Count: > 0 and <= BatchRules.MaxItems } items || !items.All(ticket.Items.Contains))
        {
            return null;
        }

        var (accepted, skipped) = (new List<ActionResponse>(), new List<BatchSkip>());
        foreach (var item in items.Distinct())
        {
            var reason = await RecheckAsync(context, item, ct).ConfigureAwait(false);
            var outcome = reason is null ? await actions.BatchAcceptAsync(context, item.Id, item.Version, ct).ConfigureAwait(false) : null;
            db.ChangeTracker.Clear();
            if (outcome?.Status == ActionStatus.Done)
            {
                accepted.Add(outcome.Response!);
            }
            else
            {
                skipped.Add(new BatchSkip(item.Id, reason ?? (outcome!.Status == ActionStatus.Stale ? "changed since the preview" : outcome.Problem ?? "refused")));
            }
        }

        return new BatchResult(accepted, skipped);
    }

    private async Task<string?> RecheckAsync(ActionContext context, BatchItem item, CancellationToken ct)
    {
        var candidate = await db.Candidates.AsNoTracking()
            .FirstOrDefaultAsync(c => c.WorkspaceId == context.WorkspaceId && c.Id == item.Id, ct).ConfigureAwait(false);
        if (candidate is null || candidate.Version != item.Version)
        {
            return "changed since the preview";
        }

        var facts = await FactsAsync([candidate], ct).ConfigureAwait(false);
        return BatchRules.Exclusion(facts[0], thresholds, clock.UtcNow);
    }

    private async Task<List<BatchFacts>> FactsAsync(IReadOnlyList<Candidate> candidates, CancellationToken ct)
    {
        var ids = candidates.Select(c => c.Id).ToList();
        var signals = candidates.SelectMany(c => c.SignalIds).Distinct().ToList();
        var members = await db.Classifications.AsNoTracking().Where(k => signals.Contains(k.SignalId)).ToListAsync(ct).ConfigureAwait(false);
        var linked = await db.Relations.AsNoTracking()
            .Where(r => ids.Contains(r.CandidateId) && (r.Kind == RelationKind.Duplicate || r.Kind == RelationKind.Related) && r.RelatedRef.StartsWith("signal:"))
            .Select(r => r.CandidateId).Distinct().ToListAsync(ct).ConfigureAwait(false);
        var confirmed = await db.Corrections.AsNoTracking()
            .Where(c => ids.Contains(c.CandidateId) && c.Field == CorrectionFields.Duplicate && c.CorrectedValue != CorrectionFields.None)
            .Select(c => new { c.CandidateId, c.SignalId }).ToListAsync(ct).ConfigureAwait(false);
        return candidates.Select(c => new BatchFacts(
            c,
            members.Where(m => c.SignalIds.Contains(m.SignalId)).ToList(),
            linked.Contains(c.Id),
            confirmed.Where(x => x.CandidateId == c.Id).Select(x => x.SignalId).ToHashSet())).ToList();
    }

    private Ticket? Read(string? token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<Ticket>(Protector().Unprotect(token, out _));
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException or FormatException)
        {
            return null;
        }
    }

    private ITimeLimitedDataProtector Protector() => protection.CreateProtector("PartnerOs.Triage.BatchAccept.v1").ToTimeLimitedDataProtector();

    private sealed record Ticket(Guid WorkspaceId, string UserId, List<BatchItem> Items);
}
