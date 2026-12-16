// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Abstractions;
using Authora.Core.Application.Audit;
using Authora.Core.Application.Exceptions;
using Authora.Core.Domain.Enums;

using Microsoft.Extensions.Logging;

namespace Authora.Core.Application.Users.SetRole;

/// <summary>
///     The Service to give a User an admin role or take it away.
/// </summary>
/// <param name="userRepository">An Instance of a IUserRepository to change the User.</param>
/// <param name="auditLog">The audit log to record the change.</param>
/// <param name="logger">The Logger to record the change.</param>
public sealed class SetRoleService(
    IUserRepository userRepository,
    IAuditLog auditLog,
    ILogger<SetRoleService> logger)
{
    /// <summary>
    ///     Sets the admin role of a User. Does nothing if the User already has it.
    /// </summary>
    /// <param name="userId">Id of the User.</param>
    /// <param name="role">The new admin role, or null to remove it.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>A Task that completes once the admin role is set.</returns>
    /// <exception cref="NotFoundException">Thrown when the User does not exist.</exception>
    /// <exception cref="ConflictException">Thrown when the User is deleted, or is the last administrator and would no longer be one.</exception>
    public async Task ExecuteAsync(Guid userId, AdminRole? role, CancellationToken cancellationToken = default)
    {
        await using var transaction = await userRepository.BeginPrivilegeChangeAsync(cancellationToken);

        var user = await userRepository.GetUserById(userId, cancellationToken)
            ?? throw new NotFoundException($"User '{userId}' was not found.");

        DeletedUserGuard.EnsureNotDeleted(user);

        var previous = user.Role;

        if (previous == role)
        {
            return;
        }

        await AdministratorGuard.EnsureNotLastAdministratorAsync(userRepository, user, cancellationToken);

        user.SetRole(role);

        auditLog.Record(role is null
            ? AuditEntry.ForUser(AuditEventTypes.Users.RoleRemoved, user.Id, $"Role '{previous}'")
            : AuditEntry.ForUser(
                AuditEventTypes.Users.RoleAssigned,
                user.Id,
                previous is null ? $"Role '{role}'" : $"Role '{role}', before '{previous}'"));

        await userRepository.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        if (role is null)
        {
            logger.RoleRemoved(user.Id, previous);
        }
        else
        {
            logger.RoleAssigned(user.Id, role);
        }
    }
}
