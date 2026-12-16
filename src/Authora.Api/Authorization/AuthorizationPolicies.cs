// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Api.Authentication;
using Authora.Core.Application.Authorization;

using Microsoft.AspNetCore.Authorization;

namespace Authora.Api.Authorization;

/// <summary>
///     Authorization policies of the admin API and the account pages.
/// </summary>
/// <remarks>
///     Every admin controller requires <see cref="AdminApi"/>, which also decides between Viewers and administrators.
///     Its actions need no policy of their own.
/// </remarks>
internal static class AuthorizationPolicies
{
    /// <summary>
    ///     Requires everything of <see cref="AdminToken"/>, and an admin role of the User: any to read, Administrator to
    ///     change something (<see cref="AdminRoleRequirement"/>).
    /// </summary>
    public const string AdminApi = "admin-api";

    /// <summary>
    ///     Requires an Access Token with the <see cref="AdminApiScope"/>, and, if MFA is required for administrators, a
    ///     multi-factor sign-in (<see cref="AdministratorMfaRequirement"/>). The Session cookie is not accepted. Does not
    ///     check the admin role: only for <c>GET /api/me</c>, which tells a User without one that they have none.
    /// </summary>
    public const string AdminToken = "admin-token";

    /// <summary>
    ///     For the account pages: requires a Session in which the User authenticated recently, see
    ///     <see cref="RecentAuthenticationRequirement"/>. Other Users are asked to sign in again. Use it for sensitive
    ///     changes, e.g. enrolling or removing a second factor or regenerating recovery codes.
    /// </summary>
    public const string RecentAuthentication = "recent-authentication";

    /// <summary>
    ///     Registers the policies.
    /// </summary>
    /// <param name="options">The authorization options.</param>
    public static void AddAuthoraPolicies(this AuthorizationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        options.AddPolicy(AdminToken, RequireAdminToken);

        options.AddPolicy(AdminApi, policy =>
        {
            RequireAdminToken(policy);
            policy.AddRequirements(new AdminRoleRequirement());
        });

        options.AddPolicy(RecentAuthentication, policy => policy
            .AddAuthenticationSchemes(SessionAuthenticationHandler.SchemeName)
            .RequireAuthenticatedUser()
            .AddRequirements(new RecentAuthenticationRequirement()));

    }

    private static void RequireAdminToken(AuthorizationPolicyBuilder policy)
    {
        policy
            .AddAuthenticationSchemes(AccessTokenAuthenticationHandler.SchemeName)
            .RequireAuthenticatedUser()
            .RequireClaim(AccessTokenClaimTypes.Scope, AdminApiScope.Name)
            .AddRequirements(new AdministratorMfaRequirement());
    }
}
