// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Api.Authentication;
using Authora.Core.Application.Authorization;
using Authora.Core.Domain.Enums;

using Microsoft.AspNetCore.Authorization;

namespace Authora.Api.Authorization;

/// <summary>
///     Checks an <see cref="AdminRoleRequirement"/> against the admin role of the User in the database.
/// </summary>
/// <remarks>
///     The method of the request decides, not a declaration on the action, so a new action that changes something cannot
///     be open to Viewers by mistake. A <c>GET</c> must therefore never change anything.
/// </remarks>
/// <param name="adminRoleReader">Reads the admin role of the User.</param>
public sealed class AdminRoleHandler(AdminRoleReader adminRoleReader) : AuthorizationHandler<AdminRoleRequirement>
{
    /// <inheritdoc/>
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        AdminRoleRequirement requirement)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(requirement);

        if (!Guid.TryParse(context.User.FindFirst(AccessTokenClaimTypes.Subject)?.Value, out var userId))
        {
            return;
        }

        var httpContext = context.Resource as HttpContext;
        var role = await adminRoleReader.GetRoleAsync(userId, httpContext?.RequestAborted ?? default);

        // Without a request, only an administrator passes.
        var isRead = httpContext is not null && HttpMethods.IsGet(httpContext.Request.Method);

        if (role == AdminRole.Administrator || (role == AdminRole.Viewer && isRead))
        {
            context.Succeed(requirement);
        }
    }
}
