// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Domain.Entities;
using Authora.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

using Npgsql;

namespace Authora.Api.IntegrationTests;

/// <summary>
///     Checks that the migrations match the model, so a changed configuration without a migration (or a wrong
///     hand-written snapshot) fails here instead of at startup, and that migrations keep the data of an upgraded
///     installation as intended.
/// </summary>
public sealed class MigrationTests(AuthoraApiFactory factory) : IClassFixture<AuthoraApiFactory>
{
    // The last migration of version 0.6.0.
    private const string InstalledMigration = "AddBrandingBackgroundPattern";


    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public void Model_HasNoPendingChanges()
    {
        var options = new DbContextOptionsBuilder<AuthoraContext>().UseNpgsql("Host=unused").Options;

        using var context = new AuthoraContext(options);

        Assert.False(context.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task AccountDeletion_IsOffAfterAnUpgrade()
    {
        await using var context = await CreateDatabaseAsync("authora_upgraded");
        await context.GetService<IMigrator>().MigrateAsync(InstalledMigration, Cancellation);
        await AddUserAsync(context);

        await context.Database.MigrateAsync(Cancellation);

        var policy = await context.RegistrationPolicies.AsNoTracking().SingleAsync(Cancellation);
        Assert.False(policy.AllowAccountDeletion);
        Assert.False(policy.Enabled);
        Assert.False(policy.RequireApproval);
    }

    [Fact]
    public async Task AccountDeletion_KeepsASavedSetting()
    {
        await using var context = await CreateDatabaseAsync("authora_saved");
        await context.GetService<IMigrator>().MigrateAsync("ConsentAttributes", Cancellation);
        await AddUserAsync(context);
        context.Add(RegistrationPolicy.CreateDefault());
        await context.SaveChangesAsync(Cancellation);

        await context.Database.MigrateAsync(Cancellation);

        Assert.True((await context.RegistrationPolicies.AsNoTracking().SingleAsync(Cancellation)).AllowAccountDeletion);
    }

    [Fact]
    public async Task AccountDeletion_IsOnForANewInstallation()
    {
        await using var context = await CreateDatabaseAsync("authora_new");

        await context.Database.MigrateAsync(Cancellation);

        // No policy is saved, so the default applies.
        Assert.False(await context.RegistrationPolicies.AnyAsync(Cancellation));
        Assert.True(RegistrationPolicy.CreateDefault().AllowAccountDeletion);
    }

    // With SQL, because the entity has columns that the older schema lacks.
    private static async Task AddUserAsync(AuthoraContext context)
    {
        await context.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO identity.users ("Id", "Email", "NormalizedEmail", "FirstName", "LastName", "FailedLoginCount", "SecurityStamp", "State", "CreatedAt")
            VALUES (gen_random_uuid(), 'ada@example.com', 'ADA@EXAMPLE.COM', 'Ada', 'Lovelace', 0, gen_random_uuid(), 1, now());
            """,
            Cancellation);
    }

    private async Task<AuthoraContext> CreateDatabaseAsync(string name)
    {
        var connection = new NpgsqlConnectionStringBuilder(factory.ConnectionString);

        await using (var owner = new NpgsqlConnection(connection.ConnectionString))
        {
            await owner.OpenAsync(Cancellation);
            await using var command = owner.CreateCommand();
            command.CommandText = $"CREATE DATABASE {name}";
            await command.ExecuteNonQueryAsync(Cancellation);
        }

        connection.Database = name;

        return new AuthoraContext(new DbContextOptionsBuilder<AuthoraContext>().UseNpgsql(connection.ConnectionString).Options);
    }
}
