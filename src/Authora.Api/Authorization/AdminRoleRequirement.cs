// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Microsoft.AspNetCore.Authorization;

namespace Authora.Api.Authorization;

/// <summary>
///     Requires the User of the Access Token to have an admin role: any to read (<c>GET</c>), Administrator for
///     everything else. Part of <see cref="AuthorizationPolicies.AdminApi"/>.
/// </summary>
public sealed class AdminRoleRequirement : IAuthorizationRequirement
{
}
