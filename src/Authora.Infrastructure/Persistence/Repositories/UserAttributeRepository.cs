// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.Text.Json;

using Authora.Core.Abstractions;
using Authora.Core.Domain.Entities;
using Authora.Core.Domain.Enums;

using Microsoft.EntityFrameworkCore;

namespace Authora.Infrastructure.Persistence.Repositories;

/// <summary>
///     Stores the definitions of custom User attributes in <c>identity.user_attributes</c> and reads the values in
///     <c>identity.users."Attributes"</c>.
/// </summary>
/// <param name="context">The DbContext of the request.</param>
public sealed class UserAttributeRepository(AuthoraContext context) : IUserAttributeRepository
{
    /// <inheritdoc/>
    public Task<ITransaction> BeginDefinitionChangeAsync(CancellationToken cancellationToken = default)
    {
        return BeginLockedAsync(shared: false, cancellationToken);
    }

    /// <inheritdoc/>
    public Task<ITransaction> BeginValueChangeAsync(CancellationToken cancellationToken = default)
    {
        // Shared: requests that set values do not wait for each other, only for creating and deleting definitions.
        return BeginLockedAsync(shared: true, cancellationToken);
    }

    private async Task<ITransaction> BeginLockedAsync(bool shared, CancellationToken cancellationToken)
    {
        var transaction = await context.BeginOrJoinTransactionAsync(cancellationToken);

        try
        {
            // Released on commit or rollback, so a failed request cannot keep it.
            await (shared
                ? context.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock_shared({AdvisoryLockKeys.UserAttributes})", cancellationToken)
                : context.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({AdvisoryLockKeys.UserAttributes})", cancellationToken));
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }

        return transaction;
    }

    /// <inheritdoc/>
    public async Task CreateAttribute(UserAttribute attribute, CancellationToken cancellationToken = default)
    {
        context.UserAttributes.Add(attribute);
        await context.SaveChangesAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<UserAttribute?> GetAttributeById(Guid id, CancellationToken cancellationToken = default)
    {
        return await context.UserAttributes
            .FirstOrDefaultAsync(attribute => attribute.Id == id, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<UserAttribute>> GetAttributes(CancellationToken cancellationToken = default)
    {
        var attributes = await context.UserAttributes
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        // Ordered here: the database may sort by its collation, the Names are compared ordinally everywhere else.
        return attributes.OrderBy(attribute => attribute.Name, StringComparer.Ordinal).ToList();
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<UserAttribute>> GetAttributesByNames(
        IReadOnlyCollection<string> names,
        CancellationToken cancellationToken = default)
    {
        if (names.Count == 0)
        {
            return [];
        }

        return await context.UserAttributes
            .Where(attribute => names.Contains(attribute.Name))
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<bool> NameExists(string name, CancellationToken cancellationToken = default)
    {
        return await context.UserAttributes
            .AnyAsync(attribute => attribute.Name == name, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<string>>> GetReleasingScopeNames(CancellationToken cancellationToken = default)
    {
        var releases = await context.Scopes
            .SelectMany(scope => scope.ReleasedAttributes.Select(attribute => new { AttributeId = attribute.Id, ScopeName = scope.Name }))
            .ToListAsync(cancellationToken);

        return releases
            .GroupBy(release => release.AttributeId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<string>)[.. group.Select(release => release.ScopeName).Order(StringComparer.Ordinal)]);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<UserAttribute>> GetReleasedAttributes(
        IReadOnlyCollection<string> scopeNames,
        CancellationToken cancellationToken = default)
    {
        if (scopeNames.Count == 0)
        {
            return [];
        }

        return await context.UserAttributes
            .AsNoTracking()
            .Where(attribute => context.Scopes.Any(scope =>
                scopeNames.Contains(scope.Name) && scope.ReleasedAttributes.Any(released => released.Id == attribute.Id)))
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<UserAttribute>> GetAttributesReleasedToClient(
        IReadOnlyCollection<string> scopeNames,
        Guid userId,
        Guid clientId,
        CancellationToken cancellationToken = default)
    {
        if (scopeNames.Count == 0)
        {
            return [];
        }

        return await context.UserAttributes
            .AsNoTracking()
            .Where(attribute => context.Scopes.Any(scope =>
                scopeNames.Contains(scope.Name) && scope.ReleasedAttributes.Any(released => released.Id == attribute.Id)))
            .Where(attribute =>
                context.Clients.Any(client => client.Id == clientId && client.IsFirstParty)
                || context.Consents.Any(consent =>
                    consent.UserId == userId
                    && consent.ClientId == clientId
                    && consent.Attributes.Any(approved => approved.Id == attribute.Id)))
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<int> CountUsersWithValue(string name, CancellationToken cancellationToken = default)
    {
        return await context.Database
            .SqlQuery<int>($"""SELECT COUNT(*)::int AS "Value" FROM identity.users WHERE "Attributes" ? {name}""")
            .SingleAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<string, JsonElement>> GetReleasedValuesOfUser(
        Guid userId,
        Guid clientId,
        IReadOnlyCollection<string> scopeNames,
        CancellationToken cancellationToken = default)
    {
        var values = await context.Users
            .Where(user => user.Id == userId)
            .Where(user => user.State == UserState.Active || user.State == UserState.Inactive)
            .Select(user => user.Attributes)
            .FirstOrDefaultAsync(cancellationToken);

        if (values is null || values.Count == 0)
        {
            return new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        }

        var attributes = await GetAttributesReleasedToClient(scopeNames, userId, clientId, cancellationToken);
        var released = new Dictionary<string, JsonElement>(StringComparer.Ordinal);

        foreach (var attribute in attributes)
        {
            if (values.TryGetValue(attribute.Name, out var value))
            {
                released[attribute.Name] = value;
            }
        }

        return released;
    }

    /// <inheritdoc/>
    public async Task<int> RemoveValues(string name, CancellationToken cancellationToken = default)
    {
        return await context.Database.ExecuteSqlAsync(
            $"""UPDATE identity.users SET "Attributes" = "Attributes" - {name} WHERE "Attributes" ? {name}""",
            cancellationToken);
    }

    /// <inheritdoc/>
    public async Task DeleteAttribute(UserAttribute attribute, CancellationToken cancellationToken = default)
    {
        // scope_released_attributes is removed by the database (cascade delete).
        context.UserAttributes.Remove(attribute);
        await context.SaveChangesAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        await context.SaveChangesAsync(cancellationToken);
    }
}
