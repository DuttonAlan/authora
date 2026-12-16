// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Abstractions;
using Authora.Core.Application.ApiRoles;
using Authora.Core.Application.Audit;
using Authora.Core.Application.Authorization;
using Authora.Core.Application.Exceptions;

using Microsoft.Extensions.Logging;

namespace Authora.Core.Application.Users.AssignApiRole;

/// <summary>
///     The Service to assign an API Role to a User.
/// </summary>
/// <param name="userRepository">An Instance of a IUserRepository to change the User.</param>
/// <param name="apiRoleRepository">An Instance of a IApiRoleRepository to get the API Role.</param>
/// <param name="adminChangeGuard">Takes the privilege lock and checks that the caller is still an administrator.</param>
/// <param name="auditLog">The audit log to record the change.</param>
/// <param name="logger">The Logger to record the assignment.</param>
public sealed class AssignUserApiRoleService(
    IUserRepository userRepository,
    IApiRoleRepository apiRoleRepository,
    AdminChangeGuard adminChangeGuard,
    IAuditLog auditLog,
    ILogger<AssignUserApiRoleService> logger)
{
    /// <summary>
    ///     Assigns an API Role to a User. Does nothing if it is already assigned directly.
    /// </summary>
    /// <param name="userId">Id of the User.</param>
    /// <param name="apiRoleId">Id of the API Role.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>A Task that completes once the API Role is assigned.</returns>
    /// <exception cref="NotFoundException">Thrown when the User or the API Role does not exist.</exception>
    /// <exception cref="ConflictException">Thrown when the User is deleted.</exception>
    /// <exception cref="ForbiddenException">Thrown when the caller is no longer an administrator.</exception>
    public async Task ExecuteAsync(
        Guid userId,
        Guid apiRoleId,
        CancellationToken cancellationToken = default)
    {
        // The lock serializes concurrent assignments of the same API Role, so the second one is a no-op.
        await using var transaction = await adminChangeGuard.BeginChangeAsync(cancellationToken);

        var user = await userRepository.GetUserWithApiRolesById(userId, cancellationToken)
            ?? throw new NotFoundException($"User '{userId}' was not found.");

        DeletedUserGuard.EnsureNotDeleted(user);

        if (user.ApiRoles.Any(apiRole => apiRole.Id == apiRoleId))
        {
            return;
        }

        var apiRole = await apiRoleRepository.GetApiRoleById(apiRoleId, cancellationToken)
            ?? throw new NotFoundException($"API Role '{apiRoleId}' was not found.");

        var entry = AuditEntry.ForUser(
            AuditEventTypes.Users.ApiRoleAssigned,
            user.Id,
            $"API Role '{apiRole.Name}' ({apiRole.Id}) of API '{apiRole.Client?.Name}' ({apiRole.ClientId})");

        user.AssignApiRole(apiRole);
        auditLog.Record(entry);

        await userRepository.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        logger.UserApiRoleAssigned(user.Id, apiRole.Id, apiRole.Name, apiRole.ClientId);
    }
}
