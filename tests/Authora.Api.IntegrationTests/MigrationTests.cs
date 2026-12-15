// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.Text;

using Authora.Core.Application.Audit.Chain;
using Authora.Core.Application.Audit.Export;
using Authora.Core.Application.Audit.Search;
using Authora.Core.Application.Audit.Verify;
using Authora.Core.Application.Paging;
using Authora.Core.Domain.Entities;
using Authora.Core.Domain.Enums;
using Authora.Infrastructure.Auditing;
using Authora.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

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

    // The last migration of version 0.7.0.
    private const string LastMigrationWithWebhooks = "RemoveBrandingDesignAndPattern";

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

    [Fact]
    public async Task RemovedWebhooks_AreDeletedWithTheirPermissions_AndTheirAuditEventsStillVerify()
    {
        await using var context = await CreateDatabaseAsync("authora_webhooks");
        await context.GetService<IMigrator>().MigrateAsync(LastMigrationWithWebhooks, Cancellation);
        await AddWebhookAsync(context);

        var webhookId = Guid.NewGuid().ToString();
        var occurredAt = DateTime.UtcNow.AddMinutes(-5);

        context.AddRange(
            AuditEvent.Create("webhook.created", AuditOutcome.Succeeded, occurredAt, null, null, "203.0.113.7", "webhook", webhookId, "Name 'SIEM'"),
            AuditEvent.Create("webhook.disabled", AuditOutcome.Succeeded, occurredAt.AddMinutes(1), null, null, null, "webhook", webhookId, "TooManyFailures"));
        await context.SaveChangesAsync(Cancellation);

        var sealer = new AuditChainSealer(context, Options.Create(new AuditChainOptions()), TimeProvider.System, NullLogger<AuditChainSealer>.Instance);
        Assert.Equal(2, await sealer.SealAsync(Cancellation));

        var head = await context.AuditChainLinks.AsNoTracking().OrderByDescending(link => link.Sequence).FirstAsync(Cancellation);

        await context.Database.MigrateAsync(Cancellation);

        // Starts Authora on the upgraded database, which seeds the Permissions.
        await using var upgraded = factory.WithWebHostBuilder(builder =>
            builder.UseSetting("ConnectionStrings:Database", context.Database.GetConnectionString()));
        await using var scope = upgraded.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;

        Assert.False(await context.Permissions.AnyAsync(permission => permission.Name.StartsWith("webhooks."), Cancellation));

        // The Role keeps its other Permissions.
        var role = await context.Roles.AsNoTracking().Include(role => role.Permissions).SingleAsync(role => role.Name == "operations", Cancellation);
        Assert.Equal("audit.read", Assert.Single(role.Permissions).Name);

        Assert.Equal(0, await context.Database
            .SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM information_schema.tables WHERE table_name LIKE 'webhook%'")
            .SingleAsync(Cancellation));

        var byArea = await services.GetRequiredService<SearchAuditEventsService>()
            .ExecuteAsync(new AuditEventFilter(Type: "webhook"), new PageRequest(1, 50), Cancellation);
        Assert.Equal(["webhook.disabled", "webhook.created"], byArea.Items.Select(auditEvent => auditEvent.Type));

        var byTarget = await services.GetRequiredService<SearchAuditEventsService>()
            .ExecuteAsync(new AuditEventFilter(TargetType: "webhook", TargetId: webhookId), new PageRequest(1, 50), Cancellation);
        Assert.Equal(2, byTarget.Total);

        using var output = new MemoryStream();
        var export = await services.GetRequiredService<AuditExportService>().ExecuteAsync(
            new AuditExportRequest(occurredAt.AddHours(-1), occurredAt.AddHours(1), "webhook"), output, Cancellation);
        Assert.Equal(2, export.Count);
        Assert.Contains(head.Hash, Encoding.UTF8.GetString(output.ToArray()), StringComparison.Ordinal);

        var verification = await services.GetRequiredService<VerifyAuditChainService>().ExecuteAsync(head.Sequence, head.Hash, Cancellation);
        Assert.True(verification.IsIntact, verification.Problem);
        Assert.True(verification.CheckpointMatches);
    }

    // With SQL, because the entities no longer exist. The Permissions are granted to a Role of the installation.
    private static async Task AddWebhookAsync(AuthoraContext context)
    {
        await context.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO auth.webhooks ("Id", "Name", "Url", "EventTypes", "ProtectedSecret", "IsEnabled", "ConsecutiveGivenUp", "CreatedAt", "EventsFrom", "UpdatedAt")
            VALUES (gen_random_uuid(), 'SIEM', 'https://siem.test/', ARRAY[]::text[], 'secret', true, 0, now(), now(), now());

            INSERT INTO auth.webhook_deliveries ("Id", "WebhookId", "AuditEventId", "EventType", "CreatedAt", "NextAttemptAt", "Attempts")
            SELECT gen_random_uuid(), "Id", gen_random_uuid(), 'user.created', now(), now(), 0 FROM auth.webhooks;

            INSERT INTO auth.webhook_outbox ("AuditEventId", "EventType", "Outcome", "OccurredAt")
            VALUES (gen_random_uuid(), 'user.created', 0, now());
            """,
            Cancellation);

        var role = Role.Create("operations", "Operations", null);

        foreach (var name in new[] { "audit.read", "webhooks.read", "webhooks.manage" })
        {
            role.GrantPermission(new Permission { Name = name });
        }

        context.Add(role);
        await context.SaveChangesAsync(Cancellation);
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
