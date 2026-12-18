// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Microsoft.Net.Http.Headers;

namespace Authora.Api.Authentication;

/// <summary>
///     Reads the Access Token of a request to a resource of Authora (UserInfo, admin API) from the Authorization header,
///     sent as <c>Bearer</c> (RFC 6750), and writes the <c>WWW-Authenticate</c> challenges.
/// </summary>
internal static class ResourceAuthorization
{
    /// <summary>
    ///     The scheme of Bearer tokens (RFC 6750).
    /// </summary>
    public const string BearerScheme = "Bearer";

    /// <summary>
    ///     Reads the Bearer token of a request.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The token, empty if the header has none, or null if the request has no Bearer Authorization header.</returns>
    public static string? Read(HttpRequest request)
    {
        string? authorization = request.Headers.Authorization;

        if (authorization is null || !authorization.StartsWith(BearerScheme + " ", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return authorization[(BearerScheme.Length + 1)..].Trim();
    }

    /// <summary>
    ///     Adds the challenge for a request without a token (RFC 6750, Section 3).
    /// </summary>
    /// <param name="response">The response.</param>
    public static void AppendChallenge(HttpResponse response)
    {
        response.Headers.Append(HeaderNames.WWWAuthenticate, BearerScheme);
    }

    /// <summary>
    ///     Adds the challenge for a rejected token (RFC 6750, Section 3).
    /// </summary>
    /// <param name="context">The HttpContext of the request.</param>
    /// <param name="error">The error code, see <see cref="Core.Application.OAuth.OAuthErrors"/>.</param>
    /// <param name="description">The description, or null to send none.</param>
    /// <param name="parameters">Further parameters of the challenge, e.g. <c>scope="openid"</c>, or null.</param>
    public static void AppendErrorChallenge(HttpContext context, string error, string? description, string? parameters = null)
    {
        var challenge = $"{BearerScheme} error=\"{error}\"";

        if (description is not null)
        {
            challenge += $", error_description=\"{description}\"";
        }

        if (parameters is not null)
        {
            challenge += $", {parameters}";
        }

        context.Response.Headers.Append(HeaderNames.WWWAuthenticate, challenge);
    }
}
