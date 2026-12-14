using Npgsql;

namespace PartnerOs.Persistence;

/// <summary>
/// Connection settings, bound from the "Database" section. The password comes from user-secrets or
/// the environment (Database__Password), never from a committed file.
/// </summary>
public sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    public string Host { get; set; } = "127.0.0.1";

    public int Port { get; set; } = 5432;

    public string Database { get; set; } = string.Empty;

    public string Username { get; set; } = string.Empty;

    public string? Password { get; set; }

    /// <summary>Apply pending migrations when the host starts (ADR-0011: migrations applied by the app).</summary>
    public bool MigrateOnStartup { get; set; }

    public string BuildConnectionString()
    {
        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = Host,
            Port = Port,
            Database = Database,
            Username = Username,
            Password = Password,
        };
        return builder.ConnectionString;
    }
}
