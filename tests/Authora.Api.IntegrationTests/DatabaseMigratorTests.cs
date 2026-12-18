// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Api.Commands;
using Authora.Infrastructure.Persistence;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Npgsql;

namespace Authora.Api.IntegrationTests;

/// <summary>
///     Checks the two ways to apply the migrations, each on a new, empty database: the command <c>migrate</c> and
///     <c>Authora:Database:MigrateAtStartup</c>.
/// </summary>
public sealed class DatabaseMigratorTests(AuthoraApiFactory factory) : IClassFixture<AuthoraApiFactory>
{
    [Fact]
    public async Task MigrateAtStartup_SeveralInstancesOnEmptyDatabase_AllBecomeHealthy()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var connectionString = await CreateDatabaseAsync();

        await using var first = CreateInstance(connectionString, migrateAtStartup: true);
        await using var second = CreateInstance(connectionString, migrateAtStartup: true);
        await using var third = CreateInstance(connectionString, migrateAtStartup: true);
        WebApplicationFactory<Program>[] instances = [first, second, third];

        await Task.WhenAll(instances.Select(instance => Task.Run(() => instance.Server, cancellationToken)));

        foreach (var instance in instances)
        {
            using var client = instance.CreateClient();
            using var response = await client.GetAsync("/health", cancellationToken);

            Assert.True(response.IsSuccessStatusCode);
        }
    }

    [Fact]
    public async Task Start_WithoutSettingOnEmptyDatabase_DoesNotMigrate()
    {
        var connectionString = await CreateDatabaseAsync();

        await using var instance = CreateInstance(connectionString, migrateAtStartup: false);

        Assert.ThrowsAny<Exception>(() => instance.Server);
        Assert.NotEmpty(await GetPendingAsync(connectionString));
    }

    [Fact]
    public async Task Command_OnEmptyDatabase_MigratesAndCanRunAgain()
    {
        var connectionString = await CreateDatabaseAsync();

        var first = await RunAsync(connectionString, MigrateCommand.Name);
        var pending = await GetPendingAsync(connectionString);
        var second = await RunAsync(connectionString, MigrateCommand.Name);

        Assert.Equal((0, "Done."), (first.ExitCode, first.Output.Trim()));
        Assert.Empty(pending);
        Assert.Equal((0, "Done."), (second.ExitCode, second.Output.Trim()));
    }

    [Fact]
    public async Task Command_SeveralAtOnce_AllSucceed()
    {
        for (var round = 0; round < 5; round++)
        {
            var connectionString = await CreateDatabaseAsync();

            var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => RunAsync(connectionString, MigrateCommand.Name)));

            Assert.All(results, result => Assert.Equal((0, ""), (result.ExitCode, result.Error)));
            Assert.Empty(await GetPendingAsync(connectionString));
        }
    }

    [Fact]
    public async Task Command_WithoutDatabase_CreatesIt()
    {
        var missing = new NpgsqlConnectionStringBuilder(factory.ConnectionString) { Database = $"missing_{Guid.NewGuid():N}" };

        var result = await RunAsync(missing.ConnectionString, MigrateCommand.Name);

        Assert.Equal((0, ""), (result.ExitCode, result.Error));
        Assert.Empty(await GetPendingAsync(missing.ConnectionString));
    }

    [Fact]
    public async Task Command_WithoutRights_Fails()
    {
        var owner = new NpgsqlConnectionStringBuilder(await CreateDatabaseAsync());
        var role = $"reader_{Guid.NewGuid():N}";

        await ExecuteAsync(owner.ConnectionString, $"CREATE ROLE {role} LOGIN PASSWORD 'reader-password'");

        var restricted = new NpgsqlConnectionStringBuilder(owner.ConnectionString) { Username = role, Password = "reader-password" };
        var result = await RunAsync(restricted.ConnectionString, MigrateCommand.Name);

        Assert.Equal(1, result.ExitCode);
        Assert.Contains("permission denied", result.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("Done.", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Command_WithUnknownArgument_PrintsUsage()
    {
        var result = await RunAsync(factory.ConnectionString, MigrateCommand.Name, "now");

        Assert.Equal(2, result.ExitCode);
        Assert.Contains("Usage", result.Error, StringComparison.Ordinal);
    }

    private WebApplicationFactory<Program> CreateInstance(string connectionString, bool migrateAtStartup) =>
        factory.WithWebHostBuilder(builder => builder
            .UseSetting("ConnectionStrings:Database", connectionString)
            .UseSetting("Authora:Database:MigrateAtStartup", migrateAtStartup.ToString()));

    // Without the host, which would seed the database when it starts.
    private static async Task<(int ExitCode, string Output, string Error)> RunAsync(string connectionString, params string[] args)
    {
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddDbContext<AuthoraContext>(options => options.UseNpgsql(connectionString))
            .AddTransient<DatabaseMigrator>()
            .BuildServiceProvider();
        await using var output = new StringWriter();
        await using var error = new StringWriter();

        var exitCode = await MigrateCommand.RunAsync(services, args, output, error);

        return (exitCode, output.ToString(), error.ToString());
    }

    private static async Task<IEnumerable<string>> GetPendingAsync(string connectionString)
    {
        await using var context = new AuthoraContext(new DbContextOptionsBuilder<AuthoraContext>().UseNpgsql(connectionString).Options);

        return await context.Database.GetPendingMigrationsAsync(TestContext.Current.CancellationToken);
    }

    private async Task<string> CreateDatabaseAsync()
    {
        var name = $"empty_{Guid.NewGuid():N}";
        await ExecuteAsync(factory.ConnectionString, $"CREATE DATABASE {name}");

        return new NpgsqlConnectionStringBuilder(factory.ConnectionString) { Database = name }.ConnectionString;
    }

    private static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);

        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }
}
