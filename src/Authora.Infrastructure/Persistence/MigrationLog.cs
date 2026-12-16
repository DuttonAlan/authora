// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Microsoft.Extensions.Logging;

namespace Authora.Infrastructure.Persistence;

/// <summary>
///     Log messages of the database migrations.
/// </summary>
internal static partial class MigrationLog
{
    [LoggerMessage(EventId = 7010, Level = LogLevel.Information, Message = "The database schema is now at migration {Migration}; {Count} migration(s) were pending.")]
    public static partial void SchemaMigrated(this ILogger logger, string migration, int count);

    [LoggerMessage(EventId = 7011, Level = LogLevel.Error, Message = "The database schema is outdated: {Count} migration(s) are pending. Back up the database, then run the command 'migrate', or set 'Authora:Database:MigrateAtStartup' to true.")]
    public static partial void MigrationsPending(this ILogger logger, int count);
}
