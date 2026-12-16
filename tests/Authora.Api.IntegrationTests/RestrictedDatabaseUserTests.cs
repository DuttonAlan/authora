// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Abstractions;
using Authora.Core.Application.Audit;
using Authora.Infrastructure.Auditing;
using Authora.Infrastructure.Cleanup;
using Authora.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Npgsql;

namespace Authora.Api.IntegrationTests;

/// <summary>
///     Runs Authora as the restricted database user of <c>docs/how-to/deploy-to-production.md</c>. All other tests
///     connect as the owner of the database, who may do everything.
/// </summary>
public sealed class RestrictedDatabaseUserTests(AuthoraApiFactory factory) : IClassFixture<AuthoraApiFactory>
{
    private const string Database = "authora_restricted";

    private const string Password = "restricted-password";

    // The statements of the guide. Change both together.
    private const string Grants = """
        GRANT USAGE ON SCHEMA identity, auth, audit TO authora_app;
        GRANT SELECT ON public."__EFMigrationsHistory" TO authora_app;

        GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA identity, auth TO authora_app;
        GRANT SELECT, INSERT, DELETE ON ALL TABLES IN SCHEMA audit TO authora_app;

        ALTER DEFAULT PRIVILEGES IN SCHEMA identity, auth GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO authora_app;
        ALTER DEFAULT PRIVILEGES IN SCHEMA audit GRANT SELECT, INSERT, DELETE ON TABLES TO authora_app;
        """;

    // Like tables of later migrations, created after the grants, so they only get the default privileges.
    private const string LaterTables = """
        CREATE TABLE identity.later (value integer);
        CREATE TABLE auth.later (value integer);
        CREATE TABLE audit.later (value integer);
        """;

    [Fact]
    public async Task RestrictedUser_WorksAndCannotChangeAuditEvents()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await using var restricted = factory.WithWebHostBuilder(builder =>
            builder.UseSetting("ConnectionStrings:Database", CreateRestrictedDatabase()));

        // Starts the host, which seeds the database.
        await using var scope = restricted.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var context = services.GetRequiredService<AuthoraContext>();

        await services.GetRequiredService<IAuditLog>().RecordNowAsync(new AuditEntry("restricted.event"), cancellationToken);
        await services.GetRequiredService<AuditChainSealer>().SealAsync(cancellationToken);

        // Far in the future, so the audit events and their links are deleted too.
        Assert.True(await services.GetRequiredService<ExpiredDataCleaner>().CleanAsync(DateTime.UtcNow.AddYears(2), cancellationToken));

        await context.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO identity.later VALUES (1);
            UPDATE identity.later SET value = 2;
            DELETE FROM identity.later;

            INSERT INTO auth.later VALUES (1);
            UPDATE auth.later SET value = 2;
            DELETE FROM auth.later;

            INSERT INTO audit.later VALUES (1);
            DELETE FROM audit.later;
            """,
            cancellationToken);

        foreach (var sql in new[]
        {
            "UPDATE audit.events SET \"Details\" = 'changed'",
            "UPDATE audit.chain SET \"Hash\" = 'changed'",
            "UPDATE audit.later SET value = 2"
        })
        {
            var exception = await Assert.ThrowsAsync<PostgresException>(() => context.Database.ExecuteSqlRawAsync(sql, cancellationToken));

            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, exception.SqlState);
        }
    }

    private string CreateRestrictedDatabase()
    {
        var owner = new NpgsqlConnectionStringBuilder(factory.ConnectionString);

        Execute(owner.ConnectionString, $"CREATE ROLE authora_app LOGIN PASSWORD '{Password}'");
        Execute(owner.ConnectionString, $"CREATE DATABASE {Database}");

        owner.Database = Database;

        using (var context = new AuthoraContext(new DbContextOptionsBuilder<AuthoraContext>().UseNpgsql(owner.ConnectionString).Options))
        {
            context.Database.Migrate();
        }

        Execute(owner.ConnectionString, Grants);
        Execute(owner.ConnectionString, LaterTables);

        return new NpgsqlConnectionStringBuilder(owner.ConnectionString) { Username = "authora_app", Password = Password }.ConnectionString;
    }

    private static void Execute(string connectionString, string sql)
    {
        using var connection = new NpgsqlConnection(connectionString);
        connection.Open();

        using var command = new NpgsqlCommand(sql, connection);
        command.ExecuteNonQuery();
    }
}
