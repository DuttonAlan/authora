// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Abstractions;
using Authora.Core.Application.Audit;
using Authora.Core.Application.Authorization;
using Authora.Core.Application.Exceptions;
using Authora.Core.Domain.Enums;

using Microsoft.Extensions.Logging;

namespace Authora.Core.Application.Users.Delete;

/// <summary>
///     The Service to delete a User.
/// </summary>
/// <param name="userRepository">An Instance of a IUserRepository to delete a User.</param>
/// <param name="userDeletion">The steps of the deletion.</param>
/// <param name="privilegeGuard">The guard that checks that the caller holds all Permissions of the User.</param>
/// <param name="timeProvider">The TimeProvider for the revocation time.</param>
/// <param name="auditLog">The audit log to record the change.</param>
/// <param name="logger">The Logger to record the deletion.</param>
public sealed class DeleteUserService(
    IUserRepository userRepository,
    UserDeletion userDeletion,
    PrivilegeGuard privilegeGuard,
    TimeProvider timeProvider,
    IAuditLog auditLog,
    ILogger<DeleteUserService> logger)
{
    /// <summary>
    ///     Deletes a User based on the Id.
    /// </summary>
    /// <remarks>
    ///     This is a soft delete: the User is set to <see cref="UserState.Deleted"/> and kept for history, with the
    ///     Email and Name anonymized, so the Email can be used by a new User.
    ///     The Security Stamp is rotated, so all Sessions and Refresh Tokens of the User become invalid. The Sessions
    ///     and their Grants are revoked, and their Clients notified (back-channel logout).
    ///     The Consents, the authenticator app, the recovery codes, the passkeys and the linked accounts at identity
    ///     providers of the User are deleted, see <see cref="UserDeletion"/>.
    ///     Does nothing if the User does not exist or is already deleted.
    /// </remarks>
    /// <param name="id">Id of the User.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>A Task that completes once the User is deleted.</returns>
    /// <exception cref="ConflictException">Thrown when the User is the last administrator.</exception>
    /// <exception cref="ForbiddenException">Thrown when the caller may not act on the User.</exception>
    public async Task ExecuteAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await privilegeGuard.BeginChangeAsync(cancellationToken);

        var user = await userRepository.GetUserById(id, cancellationToken);

        if (user is null || user.State == UserState.Deleted)
        {
            return;
        }

        var entry = AuditEntry.ForUser(AuditEventTypes.Users.Deleted, user.Id);

        await privilegeGuard.EnsureCanActOnUserAsync(user.Id, entry, cancellationToken);
        await AdministratorGuard.EnsureNotLastAdministratorAsync(userRepository, user, cancellationToken);

        await userDeletion.DeleteAsync(user, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);

        auditLog.Record(entry);

        await userRepository.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        await userDeletion.CompleteAsync(user.Id, cancellationToken);

        logger.UserDeleted(user.Id);
    }
}
