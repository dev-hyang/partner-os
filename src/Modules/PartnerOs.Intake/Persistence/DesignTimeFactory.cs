using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using PartnerOs.Persistence;

namespace PartnerOs.Intake.Persistence;

/// <summary>Used by `dotnet ef migrations add` only; it never connects, so it needs no password.</summary>
internal sealed class DesignTimeFactory : IDesignTimeDbContextFactory<IntakeDbContext>
{
    public IntakeDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<IntakeDbContext>();
        options.UseModuleNpgsql("Host=localhost;Database=design_time", IntakeDbContext.Schema, npgsql => npgsql.UseVector());
        return new IntakeDbContext(options.Options);
    }
}
