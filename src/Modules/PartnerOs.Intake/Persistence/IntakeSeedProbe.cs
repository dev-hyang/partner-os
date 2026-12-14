using Microsoft.EntityFrameworkCore;
using Npgsql;
using PartnerOs.Intake.Contracts;

namespace PartnerOs.Intake.Persistence;

internal sealed class IntakeSeedProbe(IntakeDbContext context) : IIntakeSeedProbe
{
    public async Task<bool> HasFixtureSignalsAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await context.Signals.AnyAsync(s => s.Origin == SignalOrigins.Fixture, cancellationToken);
        }
        catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.UndefinedTable or PostgresErrorCodes.InvalidSchemaName)
        {
            // Not migrated yet, so nothing can have been seeded.
            return false;
        }
    }
}
