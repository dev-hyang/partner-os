using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using PartnerOs.Scheduling.Persistence;

namespace PartnerOs.Scheduling.Runs;

/// <summary>One runner per source, across processes and instances (ADR-0009 §3, PRD S1 US-7).</summary>
internal interface ISourceLockProvider
{
    /// <returns>A held lock, released on dispose; null when another run holds it.</returns>
    Task<IAsyncDisposable?> TryAcquireAsync(Guid workspaceId, string source, CancellationToken cancellationToken);
}

/// <summary>
/// A session-level Postgres advisory lock on a dedicated connection. If the process dies, Postgres releases the
/// lock with the connection, so a crash cannot leave a source locked.
/// </summary>
internal sealed class PostgresSourceLockProvider(SchedulingDbContext db) : ISourceLockProvider
{
    public async Task<IAsyncDisposable?> TryAcquireAsync(Guid workspaceId, string source, CancellationToken cancellationToken)
    {
        var connectionString = db.Database.GetConnectionString()
            ?? throw new InvalidOperationException("The scheduling database has no connection string.");
        var key = LockKey(workspaceId, source);

        var connection = new NpgsqlConnection(connectionString);
        try
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var command = new NpgsqlCommand("SELECT pg_try_advisory_lock(@key)", connection);
            command.Parameters.AddWithValue("key", key);
            var acquired = (bool)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
            if (acquired)
            {
                return new HeldLock(connection, key);
            }
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }

        await connection.DisposeAsync().ConfigureAwait(false);
        return null;
    }

    /// <summary>A stable 64-bit key: the first 8 bytes of SHA-256 over "scan:&lt;workspace&gt;:&lt;source&gt;".</summary>
    internal static long LockKey(Guid workspaceId, string source)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"partneros:scan:{workspaceId:N}:{source}"));
        return BitConverter.ToInt64(bytes, 0);
    }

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
