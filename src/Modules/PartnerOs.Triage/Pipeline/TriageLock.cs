using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using PartnerOs.Triage.Persistence;

namespace PartnerOs.Triage.Pipeline;

/// <summary>
/// One triage pass per workspace at a time (ADR-0017 follow-up). Scheduling locks per source, so two runs of different
/// sources can overlap; without this they would read the same pending backlog and classify, group and count it twice.
/// </summary>
internal interface ITriageLock
{
    /// <summary>Waits for the workspace's lock; released on dispose.</summary>
    Task<IAsyncDisposable> AcquireAsync(Guid workspaceId, CancellationToken cancellationToken);
}

/// <summary>
/// A session-level Postgres advisory lock on a dedicated connection. The second run waits, then triages whatever is
/// still pending, so its own signals are not left for the next run. A crash releases the lock with the connection.
/// </summary>
internal sealed class PostgresTriageLock(TriageDbContext db) : ITriageLock
{
    public async Task<IAsyncDisposable> AcquireAsync(Guid workspaceId, CancellationToken cancellationToken)
    {
        var connectionString = db.Database.GetConnectionString()
            ?? throw new InvalidOperationException("The triage database has no connection string.");
        var key = LockKey(workspaceId);
        var connection = new NpgsqlConnection(connectionString);
        try
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var command = new NpgsqlCommand("SELECT pg_advisory_lock(@key)", connection);
            command.Parameters.AddWithValue("key", key);
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            return new HeldLock(connection, key);
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>A stable 64-bit key: the first 8 bytes of SHA-256 over "partneros:triage:&lt;workspace&gt;".</summary>
    internal static long LockKey(Guid workspaceId) =>
        BitConverter.ToInt64(SHA256.HashData(Encoding.UTF8.GetBytes($"partneros:triage:{workspaceId:N}")), 0);

    private sealed class HeldLock(NpgsqlConnection connection, long key) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            try
            {
                await using var command = new NpgsqlCommand("SELECT pg_advisory_unlock(@key)", connection);
                command.Parameters.AddWithValue("key", key);
                await command.ExecuteScalarAsync().ConfigureAwait(false);
            }
            finally
            {
                // Closing the session releases the lock even if the unlock call failed.
                await connection.DisposeAsync().ConfigureAwait(false);
            }
        }
    }
}
