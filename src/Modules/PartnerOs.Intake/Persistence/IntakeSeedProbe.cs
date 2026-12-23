using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using PartnerOs.Intake.Contracts;
using PartnerOs.Intake.Domain;

namespace PartnerOs.Intake.Persistence;

internal sealed class IntakeSeedProbe(IntakeDbContext context) : IIntakeSeedProbe
{
    public Task<bool> HasFixtureSignalsAsync(CancellationToken cancellationToken) =>
        AnyAsync(s => s.Origin == SignalOrigins.Fixture, cancellationToken);

    public Task<bool> HasRealSignalsAsync(CancellationToken cancellationToken) =>
        AnyAsync(s => s.Origin != SignalOrigins.Fixture, cancellationToken);

    private async Task<bool> AnyAsync(Expression<Func<Signal, bool>> match, CancellationToken cancellationToken)
    {
        try
        {
            return await context.Signals.AnyAsync(match, cancellationToken);
        }
        catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.UndefinedTable or PostgresErrorCodes.InvalidSchemaName)
        {
            // Not migrated yet, so nothing can have been stored.
            return false;
        }
    }
}
