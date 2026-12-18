// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace Authora.Infrastructure.Persistence;

/// <summary>
///     Applies the database migrations of this version, for the command <c>migrate</c> and for
///     <see cref="DatabaseOptions.MigrateAtStartup"/>.
/// </summary>
/// <param name="context">The DbContext whose database is migrated.</param>
/// <param name="logger">The Logger to record the result.</param>
public sealed class DatabaseMigrator(AuthoraContext context, ILogger<DatabaseMigrator> logger)
{
    // For waiting until another instance has applied the migrations.
    private static readonly TimeSpan LockTimeout = TimeSpan.FromMinutes(10);

    /// <summary>
    ///     Applies all pending migrations. Several instances can call it at the same time: one applies them and the
    ///     others wait.
    /// </summary>
    /// <param name="cancellationToken">CancellationToken to cancel the migration.</param>
    /// <returns>A Task that completes once the schema is up to date.</returns>
    public async Task MigrateAsync(CancellationToken cancellationToken = default)
    {
        // Without pending migrations, nothing is locked, so a database user that may only read the history can start too.
        var pending = await GetPendingAsync(cancellationToken);

        if (pending.Count == 0)
        {
            return;
        }

        await MigrateUnderLockAsync(cancellationToken);

        // Not "applied": another instance may have done it while this one waited for the lock.
        logger.SchemaMigrated(pending[^1], pending.Count);
    }

    /// <summary>
    ///     Logs an error with what to do if migrations are pending. Does not stop the start: an instance of the next
    ///     version may wait for its migrations, and reports <c>Unhealthy</c> until then.
    /// </summary>
    /// <param name="cancellationToken">CancellationToken to cancel the check.</param>
    /// <returns>A Task that completes once the migrations are checked.</returns>
    public async Task WarnIfPendingAsync(CancellationToken cancellationToken = default)
    {
        var pending = await GetPendingAsync(cancellationToken);

        if (pending.Count > 0)
        {
            logger.MigrationsPending(pending.Count);
        }
    }

    private async Task MigrateUnderLockAsync(CancellationToken cancellationToken)
    {
        // The lock needs a connection, so a missing database is created here and not by MigrateAsync.
        var creator = context.GetService<IRelationalDatabaseCreator>();

        if (!await creator.ExistsAsync(cancellationToken))
        {
            await creator.CreateAsync(cancellationToken);
        }

        // EF Core locks the migration history only until it commits a migration. With several pending ones, a waiting
        // instance could get in between and apply the next one a second time. So a session-level lock covers the run.
        await context.Database.OpenConnectionAsync(cancellationToken);

        try
        {
            var commandTimeout = context.Database.GetCommandTimeout();
            context.Database.SetCommandTimeout(LockTimeout);
            await context.Database.ExecuteSqlAsync($"SELECT pg_advisory_lock({AdvisoryLockKeys.Migrations})", cancellationToken);
            context.Database.SetCommandTimeout(commandTimeout);

            try
            {
                await context.Database.MigrateAsync(cancellationToken);
            }
            finally
            {
                // Without the token: the lock must be released before the connection goes back to the pool.
                await context.Database.ExecuteSqlAsync(
                    $"SELECT pg_advisory_unlock({AdvisoryLockKeys.Migrations})",
                    CancellationToken.None);
            }
        }
        finally
        {
            await context.Database.CloseConnectionAsync();
        }
    }

    private async Task<List<string>> GetPendingAsync(CancellationToken cancellationToken) =>
        [.. await context.Database.GetPendingMigrationsAsync(cancellationToken)];
}
