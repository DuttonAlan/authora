// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.Data.Common;

using Authora.Infrastructure.Persistence;

namespace Authora.Api.Commands;

/// <summary>
///     The command <c>migrate</c>, which applies the database migrations of this version instead of starting the server.
/// </summary>
internal static class MigrateCommand
{
    /// <summary>
    ///     The first argument that selects the command.
    /// </summary>
    public const string Name = "migrate";

    /// <summary>
    ///     Applies all pending migrations.
    /// </summary>
    /// <param name="services">The services of the application, which is not started.</param>
    /// <param name="args">The arguments, starting with <see cref="Name"/>.</param>
    /// <param name="output">Receives the confirmation.</param>
    /// <param name="error">Receives the error messages.</param>
    /// <returns>The exit code: 0 for success, 1 if the database refused the connection or a migration, 2 for wrong arguments.</returns>
    public static async Task<int> RunAsync(IServiceProvider services, string[] args, TextWriter output, TextWriter error)
    {
        if (args is not [Name])
        {
            await error.WriteLineAsync($"Usage: {Name}");

            return 2;
        }

        await using var scope = services.CreateAsyncScope();

        try
        {
            await scope.ServiceProvider.GetRequiredService<DatabaseMigrator>().MigrateAsync();
        }
        catch (DbException exception)
        {
            await error.WriteLineAsync($"The migrations could not be applied: {exception.Message}");

            return 1;
        }

        await output.WriteLineAsync("Done.");

        return 0;
    }
}
