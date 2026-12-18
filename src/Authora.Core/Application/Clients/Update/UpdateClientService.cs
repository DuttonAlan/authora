// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Abstractions;
using Authora.Core.Application.Audit;
using Authora.Core.Application.Exceptions;
using Authora.Core.Application.OAuth;
using Authora.Core.Domain;
using Authora.Core.Domain.Entities;
using Authora.Core.Domain.Enums;
using Authora.Core.Domain.Exceptions;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Authora.Core.Application.Clients.Update;

/// <summary>
///     The Service to update an existing Client.
/// </summary>
/// <param name="clientRepository">An Instance of a IClientRepository to update a Client.</param>

/// <param name="oauthOptions">The OAuth settings with the Issuer and whether Resource Identifiers may use HTTP.</param>
/// <param name="auditLog">The audit log to record the change.</param>
/// <param name="logger">The Logger to record the update.</param>
public sealed class UpdateClientService(
    IClientRepository clientRepository,

    IOptions<OAuthOptions> oauthOptions,
    IAuditLog auditLog,
    ILogger<UpdateClientService> logger)
{
    /// <summary>
    ///     Updates the Name, Grant Types, token lifetimes and API settings of an existing Client.
    /// </summary>
    /// <param name="id">Id of the Client.</param>
    /// <param name="request">The request to update the Client.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>A Task that completes once the Client is updated.</returns>
    /// <exception cref="NotFoundException">Thrown when the Client does not exist.</exception>
    /// <exception cref="DomainValidationException">Thrown when a value is invalid.</exception>
    /// <exception cref="ConflictException">
    ///     Thrown when client_credentials should be allowed for a first-party Client, or another Client has the
    ///     Resource Identifier.
    /// </exception>
    public async Task ExecuteAsync(
        Guid id,
        UpdateClientRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        // The Resource Identifier and the settings that require it are checked against each other; each request writes
        // only what it changed. Locked before loading, so concurrent changes see each other's saved values.
        var changesCheckedSettings = request.ResourceIdentifier is not null
            || request.RequiresResourceIndicator is not null
            || request.AccessTokenFormat is not null
            || request.MaxAccessTokenLifetime is not null;

        await using var transaction = changesCheckedSettings
            ? await clientRepository.BeginSettingsChangeAsync(id, cancellationToken)
            : null;

        var client = await clientRepository.GetClientById(id, cancellationToken)
            ?? throw new NotFoundException($"Client '{id}' was not found.");

        if (request.Name is not null)
        {
            client.SetName(request.Name);
        }

        if (request.GrantTypes is not null)
        {
            var grantTypes = GrantTypeNames.Parse(request.GrantTypes);

            // With a Secret, client_credentials would give tokens for the Scopes of a first-party Client without any
            // User, so the Client must be marked as third-party first, see AddRedirectUriService.
            // Keeping or removing it is always allowed.
            if (client.IsFirstParty
                && grantTypes.HasFlag(GrantTypes.ClientCredentials)
                && !client.IsGrantTypeAllowed(GrantTypes.ClientCredentials))
            {
                throw new ConflictException(
                    $"Client '{id}' is first-party, so client_credentials cannot be allowed. Mark it as third-party first.");
            }

            client.SetAllowedGrantTypes(grantTypes);
        }

        // Both lifetimes are validated together, because the Refresh Token TTL must exceed the Access Token TTL.
        client.SetTokenLifetimes(
            request.AccessTokenTTL ?? client.AccessTokenTTL,
            request.RefreshTokenTTL ?? client.RefreshTokenTTL);


        // The Resource Identifier decides which tokens the Client sees at introspection, like a served Scope.
        if (request.ResourceIdentifier is not null)
        {
            await SetResourceIdentifierAsync(client, request.ResourceIdentifier, cancellationToken);
        }

        if (request.RequiresResourceIndicator is { } requiresResourceIndicator)
        {
            client.SetRequiresResourceIndicator(requiresResourceIndicator);
        }

        if (request.AccessTokenFormat is { } accessTokenFormat)
        {
            client.SetAccessTokenFormat(accessTokenFormat);
        }

        if (request.MaxAccessTokenLifetime is { } maxAccessTokenLifetime)
        {
            client.SetMaxAccessTokenLifetime(maxAccessTokenLifetime);
        }

        auditLog.Record(AuditEntry.ForClient(AuditEventTypes.Clients.Updated, client.Id, GetUpdatedDetails(client)));

        await clientRepository.SaveChangesAsync(cancellationToken);

        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        logger.ClientUpdated(client.Id, client.Name);
    }

    /// <summary>
    ///     The Details of <see cref="AuditEventTypes.Clients.Updated"/>. The Resource Identifier may be 2048 characters
    ///     long, more than <see cref="AuditEvent.DetailsMaxLength"/>, so it is shortened visibly to
    ///     <see cref="MaxAuditedUriLength"/>, and the short settings come first.
    /// </summary>
    private static string GetUpdatedDetails(Client client)
    {
        var resource = client.ResourceIdentifier is null
            ? "no Resource Identifier"
            : $"resource parameter {(client.RequiresResourceIndicator ? "required" : "optional")}, "
                + $"Access Token format {client.AccessTokenFormat}, maximum JWT Access Token lifetime {client.MaxAccessTokenLifetime} s, "
                + $"Resource Identifier {Quote(client.ResourceIdentifier)}";

        return $"Name '{client.Name}', {resource}";
    }

    private static string Quote(string uri)
    {
        return uri.Length <= MaxAuditedUriLength
            ? $"'{uri}'"
            : $"'{TextCut.Cut(uri, MaxAuditedUriLength)}…' (shortened)";
    }

    /// <summary>
    ///     The longest URI recorded in full in the audit Details.
    /// </summary>
    private const int MaxAuditedUriLength = 300;

    private async Task SetResourceIdentifierAsync(Client client, string identifier, CancellationToken cancellationToken)
    {
        if (identifier.Length > 0)
        {
            // {Issuer}/api names Authora's own admin API and UserInfo in the resource parameter.
            if (string.Equals(identifier, AuthoraResource.GetIdentifier(oauthOptions.Value.Issuer), StringComparison.Ordinal))
            {
                throw new DomainValidationException(
                    $"The Resource Identifier '{identifier}' is reserved for Authora itself.",
                    nameof(UpdateClientRequest.ResourceIdentifier));
            }

            // Checked here for a clear message; the unique index catches concurrent changes (409 as well).
            if (identifier != client.ResourceIdentifier
                && await clientRepository.IsResourceIdentifierTaken(identifier, client.Id, cancellationToken))
            {
                throw new ConflictException($"Another Client already has the Resource Identifier '{identifier}'.");
            }
        }

        client.SetResourceIdentifier(identifier, oauthOptions.Value.AllowHttpResourceIdentifiers);
    }
}
