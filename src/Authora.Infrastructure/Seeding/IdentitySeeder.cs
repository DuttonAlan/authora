// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Abstractions;
using Authora.Core.Application.AdminUi;
using Authora.Core.Application.Audit;
using Authora.Core.Application.Authorization;
using Authora.Core.Application.OAuth;
using Authora.Core.Application.Oidc;
using Authora.Core.Application.Users.SetPassword;
using Authora.Core.Domain.Entities;
using Authora.Core.Domain.Enums;
using Authora.Core.Domain.Exceptions;
using Authora.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Authora.Infrastructure.Seeding;

/// <summary>
///     Seeds the data Authora needs at startup: the <see cref="AdminApiScope"/>, the
///     <see cref="OidcScopes"/>, the first administrator, and the Client of the admin interface.
/// </summary>
/// <remarks>
///     Idempotent: only what is missing is created, so it runs on every start. It runs at runtime instead of
///     <c>HasData</c>, because Ids are version 7 Guids created in code.
/// </remarks>
/// <param name="context">The DbContext to seed.</param>
/// <param name="passwordHasher">The hasher for the password of the first administrator.</param>
/// <param name="options">The settings of the first administrator.</param>
/// <param name="adminUiOptions">Whether the Client of the admin interface is created.</param>
/// <param name="oauthOptions">The OAuth settings with the Issuer, for the Redirect URI of the admin interface.</param>
/// <param name="auditLog">The audit log to record what was created. Saved with the seeded data.</param>
/// <param name="logger">The Logger to record what was created.</param>
public sealed class IdentitySeeder(
    AuthoraContext context,
    IPasswordHasher passwordHasher,
    IOptions<BootstrapOptions> options,
    IOptions<AdminUiOptions> adminUiOptions,
    IOptions<OAuthOptions> oauthOptions,
    IAuditLog auditLog,
    ILogger<IdentitySeeder> logger)
{
    /// <summary>
    ///     Seeds the missing data.
    /// </summary>
    /// <param name="cancellationToken">CancellationToken to cancel the seeding.</param>
    /// <returns>A Task that completes once the data is seeded.</returns>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when a regular Scope uses the Name of a System Scope, or the first administrator has to be created but has no password or an Email that is already used by another User.
    /// </exception>
    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        // Several instances starting at the same time would otherwise all try to create the same rows.
        await context.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({AdvisoryLockKeys.Seed})", cancellationToken);

        var adminApiScope = await SeedSystemScopeAsync(AdminApiScope.Name, AdminApiScope.DisplayName, AdminApiScope.Description, cancellationToken);

        foreach (var (name, displayName, description) in OidcScopes.All)
        {
            await SeedSystemScopeAsync(name, displayName, description, cancellationToken);
        }

        await context.SaveChangesAsync(cancellationToken);

        await BootstrapAdministratorAsync(cancellationToken);
        await SeedAdminUiClientAsync(adminApiScope, cancellationToken);

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task<Scope> SeedSystemScopeAsync(
        string name,
        string displayName,
        string description,
        CancellationToken cancellationToken)
    {
        var scope = await context.Scopes
            .FirstOrDefaultAsync(scope => scope.Name == name, cancellationToken);

        if (scope is null)
        {
            scope = Scope.CreateSystem(name, displayName, description);
            context.Scopes.Add(scope);

            logger.SystemScopeCreated(scope.Id, scope.Name);
        }
        else if (!scope.IsSystem)
        {
            // A regular Scope can be deleted through the API, which would remove the System Scope from every Client.
            // Never promote it either: the Clients someone allowed it would silently gain e.g. admin API access for good.
            throw new InvalidOperationException(
                $"The regular Scope '{scope.Id}' uses the Name '{name}' of a System Scope. The Name of a Scope cannot "
                + "change, so delete it through the API of the previous version or in the database, then start again.");
        }

        return scope;
    }

    private async Task BootstrapAdministratorAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;

        var administratorExists = await context.Users
            .Where(user => user.State == UserState.Active || user.State == UserState.Inactive)
            .AnyAsync(user => user.Role == AdminRole.Administrator, cancellationToken);

        if (administratorExists)
        {
            if (!string.IsNullOrEmpty(settings.Administrator.Password))
            {
                logger.BootstrapPasswordNotRemoved();
            }

            return;
        }

        if (string.IsNullOrWhiteSpace(settings.Administrator.Email))
        {
            logger.NoAdministrator();
            return;
        }

        if (string.IsNullOrEmpty(settings.Administrator.Password))
        {
            throw new InvalidOperationException(
                $"'{BootstrapOptions.SectionName}:{nameof(BootstrapOptions.Administrator)}:"
                + $"{nameof(BootstrapAdministratorOptions.Password)}' must be set to create the first administrator.");
        }

        // Here, not when the settings are validated: a password left over after the first start must not stop later ones.
        PasswordPolicy.ThrowIfInvalid(settings.Administrator.Password);

        var normalizedEmail = User.Normalize(settings.Administrator.Email);

        // Taking over an existing account would hand it administrator access without its owner noticing.
        if (await context.Users.AnyAsync(existing => existing.NormalizedEmail == normalizedEmail, cancellationToken))
        {
            throw new InvalidOperationException(
                $"The Email in '{BootstrapOptions.SectionName}:{nameof(BootstrapOptions.Administrator)}' is already used by "
                + "another User. Use a new Email for the first administrator.");
        }

        var user = User.Create(
            settings.Administrator.Email,
            "Authora",
            "Administrator",
            passwordHasher.Hash(settings.Administrator.Password));

        user.SetRole(AdminRole.Administrator);
        context.Users.Add(user);

        auditLog.Record(AuditEntry.ForUser(AuditEventTypes.System.AdministratorBootstrapped, user.Id));
        logger.AdministratorBootstrapped(user.Id);
    }

    // The Client is found by its Redirect URI. If any Client has it, nothing is created, so an administrator can
    // disable the admin interface by disabling its Client, and a deleted Client comes back on the next start.
    private async Task SeedAdminUiClientAsync(Scope adminApiScope, CancellationToken cancellationToken)
    {
        if (!adminUiOptions.Value.Enabled)
        {
            return;
        }

        var redirectUri = AdminUiOptions.GetRedirectUri(oauthOptions.Value.Issuer);

        if (await context.Clients.AnyAsync(
            client => client.RedirectUris.Any(existing => existing.Value == redirectUri),
            cancellationToken))
        {
            return;
        }

        var client = Client.Create(AdminUiOptions.ClientName, ClientType.Public);

        try
        {
            client.AddRedirectUri(redirectUri);
        }
        catch (DomainValidationException exception)
        {
            // E.g. an Issuer "http://localhost:5000", which is valid for development, but a Redirect URI over HTTP
            // must use a loopback IP address.
            logger.AdminUiClientNotCreated(redirectUri, exception.Message);
            return;
        }

        client.AllowScope(adminApiScope);

        // The admin interface is part of Authora, so administrators are not asked for consent on every sign-in, which
        // would train them to allow without reading.
        client.SetFirstParty(true);
        context.Clients.Add(client);

        auditLog.Record(AuditEntry.ForClient(AuditEventTypes.System.ClientBootstrapped, client.Id, $"Name '{client.Name}', first-party"));
        logger.AdminUiClientCreated(client.Id, redirectUri);
    }
}
