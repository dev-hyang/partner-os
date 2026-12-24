using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace PartnerOs.IntegrationTests;

internal static class Db
{
    public static async Task<object?> ScalarAsync(string connectionString, string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        return await command.ExecuteScalarAsync();
    }

    /// <summary>Asserts that SaveChanges fails with the given Postgres error (for example 23505 unique violation).</summary>
    public static async Task AssertRejectedAsync(DbContext context, string sqlState)
    {
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
        Assert.Equal(sqlState, Assert.IsType<PostgresException>(ex.InnerException).SqlState);
    }
}

internal static class RepoPaths
{
    public static string Sources { get; } = Path.Combine(FindRoot(), "eval", "scenarios", "s1", "sources");

    public static string Inbox { get; } = Path.Combine(FindRoot(), "docs", "inbox");

    public static string Catalog { get; } = Path.Combine(FindRoot(), "eval", "scenarios", "s1", "catalog.json");

    private static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "PartnerOs.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Repository root (PartnerOs.slnx) not found.");
    }
}
