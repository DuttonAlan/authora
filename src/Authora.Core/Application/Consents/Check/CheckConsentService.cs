// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Abstractions;
using Authora.Core.Application.OAuth.Authorize;
using Authora.Core.Domain.Entities;

namespace Authora.Core.Application.Consents.Check;

/// <summary>
///     The Service to decide whether the consent screen must be shown for an authorization request.
/// </summary>
/// <param name="consentRepository">An Instance of a IConsentRepository to load the Consent of the User.</param>
/// <param name="userAttributeRepository">An Instance of a IUserAttributeRepository to read the attributes the Scopes release.</param>
public sealed class CheckConsentService(IConsentRepository consentRepository, IUserAttributeRepository userAttributeRepository)
{
    /// <summary>
    ///     Gets the custom User attributes a request releases, to list them on the consent screen.
    /// </summary>
    /// <param name="request">The validated request.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>The attributes the requested Scopes release now, ordered by Display Name.</returns>
    public async Task<IReadOnlyList<UserAttribute>> GetReleasedAttributesAsync(
        ValidatedAuthorizationRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var attributes = await userAttributeRepository.GetReleasedAttributes([.. request.Scopes.Select(scope => scope.Name)], cancellationToken);

        return
        [
            .. attributes
                .OrderBy(attribute => attribute.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(attribute => attribute.Name, StringComparer.Ordinal)
        ];
    }

    /// <summary>
    ///     Checks whether the User must be asked for consent, see <see cref="ValidatedAuthorizationRequest.RequiresConsent"/>.
    /// </summary>
    /// <param name="request">The validated request.</param>
    /// <param name="userId">Id of the signed-in User.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>Whether the consent screen must be shown.</returns>
    public async Task<ConsentCheckResult> ExecuteAsync(
        ValidatedAuthorizationRequest request,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        // A first-party Client never needs a stored Consent; only prompt=consent shows the screen.
        if (request.Client.IsFirstParty)
        {
            return ToResult(request.RequiresConsent(consent: null, []));
        }

        var consent = await consentRepository.GetConsent(userId, request.Client.Id, cancellationToken);

        return ToResult(request.RequiresConsent(consent, await GetReleasedAttributesAsync(request, cancellationToken)));
    }

    private static ConsentCheckResult ToResult(bool requiresConsent)
    {
        return requiresConsent ? ConsentCheckResult.Required : ConsentCheckResult.NotRequired;
    }
}
