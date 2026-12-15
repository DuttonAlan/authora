// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Abstractions;
using Authora.Core.Application.Audit;
using Authora.Core.Application.OAuth.Authorize;
using Authora.Core.Domain.Entities;

using Microsoft.Extensions.Logging;

namespace Authora.Core.Application.Consents.Remember;

/// <summary>
///     The Service to remember that a User approved an authorization request on the consent screen.
/// </summary>
/// <param name="consentRepository">An Instance of a IConsentRepository to store the Consent.</param>
/// <param name="userAttributeRepository">An Instance of a IUserAttributeRepository to load the approved attributes.</param>
/// <param name="userRepository">An Instance of a IUserRepository to check that the User was not deleted meanwhile.</param>
/// <param name="timeProvider">The TimeProvider for the creation time.</param>
/// <param name="auditLog">The audit log to record the approval.</param>
/// <param name="logger">The Logger to record the approval.</param>
public sealed class RememberConsentService(
    IConsentRepository consentRepository,
    IUserAttributeRepository userAttributeRepository,
    IUserRepository userRepository,
    TimeProvider timeProvider,
    IAuditLog auditLog,
    ILogger<RememberConsentService> logger)
{
    /// <summary>
    ///     Creates the Consent of the User for the Client, or adds the requested Scopes and the approved
    ///     attributes it does not contain yet. Does nothing if the Consent already contains all of them, e.g. after <c>prompt=consent</c>, and for a
    ///     first-party Client, which is never asked and would ignore a revoked Consent anyway.
    /// </summary>
    /// <param name="request">The request the User approved.</param>
    /// <param name="attributes">The custom User attributes the consent screen listed, which the User approved with it.</param>
    /// <param name="userId">Id of the signed-in User.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>A Task that completes once the Consent is saved.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the User was deleted while the Consent was saved.</exception>
    public async Task ExecuteAsync(
        ValidatedAuthorizationRequest request,
        IReadOnlyCollection<UserAttribute> attributes,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(attributes);

        var client = request.Client;

        if (client.IsFirstParty)
        {
            return;
        }

        await using var transaction = await consentRepository.BeginConsentChangeAsync(userId, client.Id, cancellationToken);

        var consent = await consentRepository.GetConsent(userId, client.Id, cancellationToken);
        IReadOnlyList<string> added;

        if (consent is null)
        {
            consent = Consent.Create(userId, client, request.Scopes, timeProvider.GetUtcNow().UtcDateTime);
            consentRepository.AddConsent(consent);
            added = request.Scopes.Select(scope => scope.Name).ToList();
        }
        else
        {
            added = consent.AddScopes(request.Scopes);
        }

        // Loaded again, because the Consent must reference tracked attributes.
        var approved = await userAttributeRepository.GetAttributesByNames([.. attributes.Select(attribute => attribute.Name)], cancellationToken);
        var addedAttributes = consent.AddAttributes(approved.Where(attribute => attributes.Any(shown => shown.Id == attribute.Id)));

        if (added.Count == 0 && addedAttributes.Count == 0)
        {
            return;
        }

        var scope = string.Join(' ', added);
        string?[] changes =
        [
            added.Count == 0 ? null : $"added Scopes '{scope}'",
            addedAttributes.Count == 0 ? null : $"added User attributes '{string.Join(' ', addedAttributes.Order(StringComparer.Ordinal))}'"
        ];

        auditLog.Record(AuditEntry.ForUser(
            AuditEventTypes.Consents.Granted,
            userId,
            ConsentAuditDetails.Shorten($"Client {client.Id} '{client.Name}', {string.Join(", ", changes.OfType<string>())}")) with
        {
            ClientId = client.Id
        });

        await consentRepository.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        // Deleting the User deletes the Consents, but not one saved after that. Checked after saving, like the status
        // of a Client at the code exchange: a deletion committed before this check is seen here, one committed later
        // deletes the Consents again, see DeleteUserService.
        if (await userRepository.IsUserDeleted(userId, cancellationToken))
        {
            await consentRepository.DeleteConsentsOfUser(userId, cancellationToken);

            throw new InvalidOperationException("The signed-in User was deleted.");
        }

        logger.ConsentGranted(userId, client.Id, scope, addedAttributes.Count);
    }
}
