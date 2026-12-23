using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PartnerOs.Audit.Contracts;
using PartnerOs.Audit.Domain;
using PartnerOs.Audit.Persistence;
using PartnerOs.SharedKernel;

namespace PartnerOs.Audit.Api;

/// <param name="Before">The stored JSON as it is: redaction tokens stay tokens (CR-011).</param>
internal sealed record AuditItem(
    Guid Id, DateTimeOffset At, string Actor, string Action, string Target, string Decision, JsonElement? Before, JsonElement? After);

/// <param name="Scope"><c>all</c> or <c>own</c>: whose rows the caller may see.</param>
internal sealed record AuditPage(string Scope, IReadOnlyList<AuditItem> Items, string? Next);

/// <summary>
/// The audit trail's read side, newest first (PRD S1 §5.6, CR-011). It returns stored values only; this module has no
/// way to turn a redaction token back into a value.
/// </summary>
internal sealed class AuditReader(AuditDbContext db)
{
    public const int PageSize = 50;

    /// <param name="onlyUser">Null for every row. Otherwise the rows this account caused, without its refused calls.</param>
    public async Task<AuditPage> ListAsync(Guid workspaceId, string? onlyUser, TimeCursor? before, CancellationToken ct)
    {
        var query = db.Events.AsNoTracking().Where(e => e.WorkspaceId == workspaceId);
        if (onlyUser is not null)
        {
            var actor = $"user:{onlyUser}";
            query = query.Where(e => e.Actor == actor && e.Action != AuditRequested.AccessDenied);
        }

        if (before is not null)
        {
            query = query.Where(e => e.At < before.At || (e.At == before.At && e.Id.CompareTo(before.Id) < 0));
        }

        var rows = await query.OrderByDescending(e => e.At).ThenByDescending(e => e.Id)
            .Take(PageSize + 1).ToListAsync(ct).ConfigureAwait(false);
        var page = rows.Take(PageSize).ToList();
        var next = rows.Count > PageSize ? new TimeCursor(page[^1].At, page[^1].Id).Encode() : null;
        return new AuditPage(onlyUser is null ? "all" : "own", page.Select(Item).ToList(), next);
    }

    private static AuditItem Item(AuditEvent e) => new(
        e.Id, e.At, e.Actor, e.Action, e.Target, JsonNamingPolicy.SnakeCaseLower.ConvertName(e.Decision.ToString()), Json(e.Before), Json(e.After));

    private static JsonElement? Json(string? stored) => stored is null ? null : JsonSerializer.Deserialize<JsonElement>(stored);
}
