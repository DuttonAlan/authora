// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

namespace Authora.Core.Application.OAuth.Introspect;

/// <summary>
///     Validates the Bearer token (RFC 6750) of a request to a resource of Authora itself (UserInfo, admin API).
/// </summary>
/// <param name="accessTokenValidator">Checks that the token is active.</param>
public sealed class ResourceAccessValidator(AccessTokenValidator accessTokenValidator)
{
    /// <summary>
    ///     Validates the Access Token of a request.
    /// </summary>
    /// <param name="accessToken">The Access Token from the Authorization header.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>The active token.</returns>
    /// <exception cref="OAuthException">
    ///     Thrown with <see cref="OAuthErrors.InvalidToken"/> when the token is missing or not active.
    /// </exception>
    public async Task<ValidatedAccessToken> ValidateAsync(string accessToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(accessToken))
        {
            throw new OAuthException(OAuthErrors.InvalidToken, "The Access Token is missing.");
        }

        return await accessTokenValidator.ValidateAsync(accessToken, cancellationToken)
            ?? throw new OAuthException(OAuthErrors.InvalidToken, "The Access Token is invalid, expired or revoked.");
    }
}
