using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using PartnerOs.Persistence;

namespace PartnerOs.Access.Persistence;

/// <summary>Used by `dotnet ef migrations add` only; it never connects, so it needs no password.</summary>
internal sealed class DesignTimeFactory : IDesignTimeDbContextFactory<AccessDbContext>
{
    public AccessDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AccessDbContext>();
        options.UseModuleNpgsql("Host=localhost;Database=design_time", AccessDbContext.Schema);
        return new AccessDbContext(options.Options);
    }
}
