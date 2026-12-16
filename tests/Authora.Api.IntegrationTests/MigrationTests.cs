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

using Microsoft.AspNetCore.Mvc.Testing;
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
    private const string LastMigrationOfVersion07 = "RemoveBrandingDesignAndPattern";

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
    }

    [Fact]
    public async Task AccountDeletion_KeepsASavedSetting()
    {
        await using var context = await CreateDatabaseAsync("authora_saved");
        await context.GetService<IMigrator>().MigrateAsync("ConsentAttributes", Cancellation);
        await AddUserAsync(context);
        await AddRegistrationPolicyAsync(context, enabled: false, requireApproval: false);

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
        await context.GetService<IMigrator>().MigrateAsync(LastMigrationOfVersion07, Cancellation);
        await AddWebhookAsync(context);
        await AddRoleAsync(context, "audit.read", "webhooks.read", "webhooks.manage");

        var webhookId = Guid.NewGuid().ToString();
        var occurredAt = DateTime.UtcNow.AddMinutes(-5);

        await AssertRemovedFeatureAsync(
            context,
            "webhook",
            "webhooks.",
            "webhook%",
            AuditEvent.Create("webhook.created", AuditOutcome.Succeeded, occurredAt, null, null, "203.0.113.7", "webhook", webhookId, "Name 'SIEM'"),
            AuditEvent.Create("webhook.disabled", AuditOutcome.Succeeded, occurredAt.AddMinutes(1), null, null, null, "webhook", webhookId, "TooManyFailures"));
    }

    [Fact]
    public async Task RemovedEmailTemplates_AreDeletedWithTheirPermissions_AndTheirAuditEventsStillVerify()
    {
        await using var context = await CreateDatabaseAsync("authora_email_templates");
        await context.GetService<IMigrator>().MigrateAsync(LastMigrationOfVersion07, Cancellation);
        await context.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO identity.email_templates ("Id", "Type", "Language", "Subject", "CreatedAt")
            VALUES (gen_random_uuid(), 'PasswordReset', 'en', 'Custom subject', now());
            """,
            Cancellation);
        await AddRoleAsync(context, "audit.read", "email-templates.read", "email-templates.update");

        var occurredAt = DateTime.UtcNow.AddMinutes(-5);

        await AssertRemovedFeatureAsync(
            context,
            "email-template",
            "email-templates.",
            "email_templates",
            AuditEvent.Create("email-template.updated", AuditOutcome.Succeeded, occurredAt, null, null, "203.0.113.7", "email-template", "password-reset", "Language en, subject 'Custom subject', button built-in, intro built-in, outro built-in"),
            AuditEvent.Create("email-template.reset", AuditOutcome.Succeeded, occurredAt.AddMinutes(1), null, null, null, "email-template", "password-reset", "Language en"));
    }

    [Fact]
    public async Task RemovedUserAttributes_AreDeletedWithTheirPermissions_AndTheirAuditEventsStillVerify()
    {
        await using var context = await CreateDatabaseAsync("authora_user_attributes");
        await context.GetService<IMigrator>().MigrateAsync(LastMigrationOfVersion07, Cancellation);
        await AddUserAsync(context);
        await context.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO identity.user_attributes ("Id", "Name", "DisplayName", "Type", "IsUserEditable", "CreatedAt")
            VALUES (gen_random_uuid(), 'department', 'Department', 0, false, now());

            INSERT INTO identity.scopes ("Id", "Name", "DisplayName", "IsSystem", "CreatedAt")
            VALUES (gen_random_uuid(), 'orders.read', 'Read your orders', false, now());

            INSERT INTO identity.scope_released_attributes ("ScopeId", "UserAttributeId")
            SELECT s."Id", a."Id" FROM identity.scopes s CROSS JOIN identity.user_attributes a;

            UPDATE identity.users SET "Attributes" = jsonb_build_object('department', 'Sales');
            """,
            Cancellation);
        await AddRoleAsync(context, "audit.read", "user-attributes.read", "user-attributes.manage");

        var attributeId = Guid.NewGuid().ToString();
        var occurredAt = DateTime.UtcNow.AddMinutes(-5);

        await AssertRemovedFeatureAsync(
            context,
            "user-attribute",
            "user-attributes.",
            "%_attributes",
            AuditEvent.Create("user-attribute.created", AuditOutcome.Succeeded, occurredAt, null, null, "203.0.113.7", "user-attribute", attributeId, "Name 'department'"),
            AuditEvent.Create("user-attribute.deleted", AuditOutcome.Succeeded, occurredAt.AddMinutes(1), null, null, null, "user-attribute", attributeId, "Name 'department'"));

        // The User and the Scope stay, only the values and the release are gone.
        Assert.Equal(1, await context.Users.CountAsync(Cancellation));
        Assert.True(await context.Scopes.AnyAsync(scope => scope.Name == "orders.read", Cancellation));
        Assert.Equal(0, await context.Database
            .SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM information_schema.columns WHERE table_schema = 'identity' AND table_name = 'users' AND column_name = 'Attributes'")
            .SingleAsync(Cancellation));
    }

    [Fact]
    public async Task RemovedRegistrationApproval_DeactivatesWaitingUsers_TurnsRegistrationOff_AndItsAuditEventsStillVerify()
    {
        await using var context = await CreateDatabaseAsync("authora_registration_approval");
        await context.GetService<IMigrator>().MigrateAsync(LastMigrationOfVersion07, Cancellation);

        // Every state of version 0.7.0; 4 is waiting for approval.
        for (var state = 0; state <= 4; state++)
        {
            await AddUserAsync(context, $"state{state}@example.com", state);
        }

        await AddRegistrationPolicyAsync(context, enabled: true, requireApproval: true);

        var userId = Guid.NewGuid().ToString();
        var occurredAt = DateTime.UtcNow.AddMinutes(-5);
        var first = AuditEvent.Create("user.registered", AuditOutcome.Succeeded, occurredAt, null, null, "203.0.113.7", "user", userId, "Waiting for approval, with a password");
        var second = AuditEvent.Create("user.approved", AuditOutcome.Succeeded, occurredAt.AddMinutes(1), null, null, null, "user", userId, null);
        var head = await SealAsync(context, first, second);

        await context.Database.MigrateAsync(Cancellation);

        var states = await context.Users.AsNoTracking().ToDictionaryAsync(user => user.Email, user => user.State, Cancellation);
        Assert.Equal(UserState.Active, states["state0@example.com"]);
        Assert.Equal(UserState.Inactive, states["state1@example.com"]);
        Assert.Equal(UserState.Deactivated, states["state2@example.com"]);
        Assert.Equal(UserState.Deleted, states["state3@example.com"]);
        Assert.Equal(UserState.Deactivated, states["state4@example.com"]);

        // Otherwise registration would let in everyone who was held back before.
        var policy = await context.RegistrationPolicies.AsNoTracking().SingleAsync(Cancellation);
        Assert.False(policy.Enabled);
        Assert.True(policy.AllowAccountDeletion);

        await using var upgraded = StartUpgraded(context);
        await using var scope = upgraded.Services.CreateAsyncScope();
        await AssertEventsStillVerifyAsync(scope.ServiceProvider, "user", head, first, second);
    }

    [Fact]
    public async Task RemovedRegistrationApproval_KeepsRegistrationOn_WhenApprovalWasNotRequired()
    {
        await using var context = await CreateDatabaseAsync("authora_registration_open");
        await context.GetService<IMigrator>().MigrateAsync(LastMigrationOfVersion07, Cancellation);
        await AddRegistrationPolicyAsync(context, enabled: true, requireApproval: false);

        await context.Database.MigrateAsync(Cancellation);

        Assert.True((await context.RegistrationPolicies.AsNoTracking().SingleAsync(Cancellation)).Enabled);
    }

    [Fact]
    public async Task RemovedEmailCodeAfterPassword_KeepsTheOtherWaysToSignIn_AndDeletesOnlyItsCodes()
    {
        await using var context = await CreateDatabaseAsync("authora_email_code_after_password");
        await context.GetService<IMigrator>().MigrateAsync(LastMigrationOfVersion07, Cancellation);
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO identity.sign_in_policy ("Id", "PasswordEnabled", "EmailCodeEnabled", "PasskeyEnabled", "RequireMfa", "EmailCodeAfterPassword", "CreatedAt")
            VALUES ({SignInPolicy.SingletonId}, true, true, false, true, true, now());

            INSERT INTO auth.email_sign_in_codes ("Id", "TokenHash", "CodeHash", "IsAfterPassword", "IsKnownBrowser", "Attempts", "CreatedAt", "ExpiresAt")
            VALUES (gen_random_uuid(), 'after', 'after', true, false, 0, now(), now() + interval '10 minutes'),
                   (gen_random_uuid(), 'first', 'first', false, false, 0, now(), now() + interval '10 minutes');
            """,
            Cancellation);

        await context.Database.MigrateAsync(Cancellation);

        var policy = await context.SignInPolicies.AsNoTracking().SingleAsync(Cancellation);
        Assert.True(policy.PasswordEnabled);
        Assert.True(policy.EmailCodeEnabled);
        Assert.False(policy.PasskeyEnabled);
        Assert.True(policy.RequireMfa);

        // A code sent after the password must not become one that replaces it.
        Assert.Equal("first", (await context.EmailSignInCodes.AsNoTracking().SingleAsync(Cancellation)).TokenHash.Value);
    }

    [Fact]
    public async Task RemovedLayoutBackgroundGreysAndCorners_KeepTheRestOfTheBranding_AndTheirAuditEventsStillVerify()
    {
        await using var context = await CreateDatabaseAsync("authora_branding_layout");
        await context.GetService<IMigrator>().MigrateAsync(LastMigrationOfVersion07, Cancellation);
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO identity.branding ("Id", "ProductName", "AccentColor", "NeutralTone", "CornerStyle", "ColorScheme", "Layout", "Logo", "LogoContentType", "Background", "BackgroundContentType", "CreatedAt")
            VALUES ({Branding.SingletonId}, 'Acme Login', '#1d4ed8', 0, 0, {(int)ColorScheme.Dark}, 2, decode('0102', 'hex'), 'image/png', decode('0304', 'hex'), 'image/jpeg', now());
            """,
            Cancellation);

        var brandingId = Branding.SingletonId.ToString();
        var occurredAt = DateTime.UtcNow.AddMinutes(-5);
        var first = AuditEvent.Create("branding.background-changed", AuditOutcome.Succeeded, occurredAt, null, null, "203.0.113.7", "branding", brandingId, "image/jpeg, 2 bytes");
        var second = AuditEvent.Create("branding.background-removed", AuditOutcome.Succeeded, occurredAt.AddMinutes(1), null, null, null, "branding", brandingId, null);
        var head = await SealAsync(context, first, second);

        await context.Database.MigrateAsync(Cancellation);

        var branding = await context.Set<Branding>().AsNoTracking().SingleAsync(Cancellation);
        Assert.Equal("Acme Login", branding.ProductName);
        Assert.Equal("#1d4ed8", branding.AccentColor);
        Assert.Equal(ColorScheme.Dark, branding.ColorScheme);
        Assert.Equal([1, 2], branding.Logo);
        Assert.Equal("image/png", branding.LogoContentType);

        await using var upgraded = StartUpgraded(context);
        await using var scope = upgraded.Services.CreateAsyncScope();
        await AssertEventsStillVerifyAsync(scope.ServiceProvider, "branding", head, first, second);
    }

    /// <summary>
    ///     Seals two audit events of a feature that was removed, upgrades the database, and checks that its tables and
    ///     Permissions are gone, while the events can still be searched, exported and verified.
    /// </summary>
    /// <param name="context">The database with the older schema.</param>
    /// <param name="area">The Area of the events, which is also their target type.</param>
    /// <param name="permissionPrefix">The start of the names of the removed Permissions.</param>
    /// <param name="tablePattern">The removed tables, as a pattern for <c>LIKE</c>.</param>
    /// <param name="first">The earlier event.</param>
    /// <param name="second">The later event, with the same target.</param>
    private async Task AssertRemovedFeatureAsync(
        AuthoraContext context,
        string area,
        string permissionPrefix,
        string tablePattern,
        AuditEvent first,
        AuditEvent second)
    {
        var head = await SealAsync(context, first, second);

        await context.Database.MigrateAsync(Cancellation);

        // Starts Authora on the upgraded database, which seeds the Permissions.
        await using var upgraded = StartUpgraded(context);
        await using var scope = upgraded.Services.CreateAsyncScope();

        Assert.False(await context.Permissions.AnyAsync(permission => permission.Name.StartsWith(permissionPrefix), Cancellation));

        // The Role keeps its other Permissions.
        var role = await context.Roles.AsNoTracking().Include(role => role.Permissions).SingleAsync(role => role.Name == "operations", Cancellation);
        Assert.Equal("audit.read", Assert.Single(role.Permissions).Name);

        Assert.Equal(0, await context.Database
            .SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM information_schema.tables WHERE table_name LIKE {tablePattern}")
            .SingleAsync(Cancellation));

        await AssertEventsStillVerifyAsync(scope.ServiceProvider, area, head, first, second);
    }

    private WebApplicationFactory<Program> StartUpgraded(AuthoraContext context)
        => factory.WithWebHostBuilder(builder => builder.UseSetting("ConnectionStrings:Database", context.Database.GetConnectionString()));

    // Saves and seals the two events, and returns the end of the hash chain.
    private static async Task<AuditChainLink> SealAsync(AuthoraContext context, AuditEvent first, AuditEvent second)
    {
        context.AddRange(first, second);
        await context.SaveChangesAsync(Cancellation);

        var sealer = new AuditChainSealer(context, Options.Create(new AuditChainOptions()), TimeProvider.System, NullLogger<AuditChainSealer>.Instance);
        Assert.Equal(2, await sealer.SealAsync(Cancellation));

        return await context.AuditChainLinks.AsNoTracking().OrderByDescending(link => link.Sequence).FirstAsync(Cancellation);
    }

    // Checks that the two events can still be searched, exported and verified.
    private static async Task AssertEventsStillVerifyAsync(
        IServiceProvider services,
        string area,
        AuditChainLink head,
        AuditEvent first,
        AuditEvent second)
    {
        var byArea = await services.GetRequiredService<SearchAuditEventsService>()
            .ExecuteAsync(new AuditEventFilter(Type: area), new PageRequest(1, 50), Cancellation);
        Assert.Equal([second.Type, first.Type], byArea.Items.Select(auditEvent => auditEvent.Type));
        Assert.Equal([second.Details, first.Details], byArea.Items.Select(auditEvent => auditEvent.Details));

        var byTarget = await services.GetRequiredService<SearchAuditEventsService>()
            .ExecuteAsync(new AuditEventFilter(TargetType: area, TargetId: first.TargetId), new PageRequest(1, 50), Cancellation);
        Assert.Equal(2, byTarget.Total);

        using var output = new MemoryStream();
        var export = await services.GetRequiredService<AuditExportService>().ExecuteAsync(
            new AuditExportRequest(first.OccurredAt.AddHours(-1), first.OccurredAt.AddHours(1), area), output, Cancellation);
        Assert.Equal(2, export.Count);
        Assert.Contains(head.Hash, Encoding.UTF8.GetString(output.ToArray()), StringComparison.Ordinal);

        var verification = await services.GetRequiredService<VerifyAuditChainService>().ExecuteAsync(head.Sequence, head.Hash, Cancellation);
        Assert.True(verification.IsIntact, verification.Problem);
        Assert.True(verification.CheckpointMatches);
    }

    // With SQL, because the entities no longer exist.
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
    }

    // A Role of the installation with the Permissions.
    private static async Task AddRoleAsync(AuthoraContext context, params string[] permissions)
    {
        var role = Role.Create("operations", "Operations", null);

        foreach (var name in permissions)
        {
            role.GrantPermission(new Permission { Name = name });
        }

        context.Add(role);
        await context.SaveChangesAsync(Cancellation);
    }

    // With SQL, because the entity has columns that the older schema lacks.
    private static async Task AddUserAsync(AuthoraContext context, string email = "ada@example.com", int state = 1)
    {
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO identity.users ("Id", "Email", "NormalizedEmail", "FirstName", "LastName", "FailedLoginCount", "SecurityStamp", "State", "CreatedAt")
            VALUES (gen_random_uuid(), {email}, {email.ToUpperInvariant()}, 'Ada', 'Lovelace', 0, gen_random_uuid(), {state}, now());
            """,
            Cancellation);
    }

    // With SQL, because the older schema has a column that the entity no longer has.
    private static async Task AddRegistrationPolicyAsync(AuthoraContext context, bool enabled, bool requireApproval)
    {
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO identity.registration_policy ("Id", "Enabled", "RequireApproval", "AllowAccountDeletion", "CreatedAt")
            VALUES ({RegistrationPolicy.SingletonId}, {enabled}, {requireApproval}, true, now());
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
