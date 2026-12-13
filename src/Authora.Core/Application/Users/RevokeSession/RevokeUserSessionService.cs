// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Abstractions;
using Authora.Core.Application.Account.Sessions;
using Authora.Core.Application.Audit;
using Authora.Core.Application.Authorization;
using Authora.Core.Application.Exceptions;

using Microsoft.Extensions.Logging;

namespace Authora.Core.Application.Users.RevokeSession;

/// <summary>
///     The Service for administrators to end a single Session of a User, e.g. on a lost device.
/// </summary>
/// <param name="userRepository">An Instance of a IUserRepository to find the User.</param>
/// <param name="sessionRepository">An Instance of a ISessionRepository to find the Session.</param>
/// <param name="sessionRevoker">Revokes the Session and its Grants and notifies its Clients.</param>
/// <param name="privilegeGuard">The guard that checks that the caller holds all Permissions of the User.</param>
/// <param name="timeProvider">The TimeProvider for the revocation time.</param>
/// <param name="auditLog">The audit log to record the revocation.</param>
/// <param name="logger">The Logger to record the revocation.</param>
public sealed class RevokeUserSessionService(
    IUserRepository userRepository,
    ISessionRepository sessionRepository,
    SessionRevoker sessionRevoker,
    PrivilegeGuard privilegeGuard,
    TimeProvider timeProvider,
    IAuditLog auditLog,
    ILogger<RevokeUserSessionService> logger)
{
    /// <summary>
    ///     Revokes a Session of a User and the Grants approved in it, and notifies its Clients. The other Sessions of
    ///     the User stay. Does nothing if the Session already ended.
    /// </summary>
    /// <param name="userId">Id of the User.</param>
    /// <param name="sessionId">Id of the Session.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>A Task that completes once the Session is revoked.</returns>
    /// <exception cref="NotFoundException">Thrown when the User does not exist, or the Session does not belong to the User.</exception>
    /// <exception cref="ForbiddenException">Thrown when the caller may not act on the User.</exception>
    public async Task ExecuteAsync(
        Guid userId,
        Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await privilegeGuard.BeginChangeAsync(cancellationToken);

        var user = await userRepository.GetUserById(userId, cancellationToken)
            ?? throw new NotFoundException($"User '{userId}' was not found.");

        // Another User's Session is reported like one that does not exist.
        var session = await sessionRepository.GetSessionById(sessionId, cancellationToken);

        if (session is null || session.UserId != user.Id)
        {
            throw new NotFoundException($"Session '{sessionId}' of User '{userId}' was not found.");
        }

        var entry = AuditEntry.ForUser(AuditEventTypes.Sessions.Revoked, user.Id, $"Session {session.Id}");

        await privilegeGuard.EnsureCanActOnUserAsync(user.Id, entry, cancellationToken);

        // Of concurrent revocations, only one revokes the Session and records the event.
        if (!await sessionRevoker.RevokeSessionAsync(user.Id, session.Id, timeProvider.GetUtcNow().UtcDateTime, cancellationToken))
        {
            return;
        }

        auditLog.Record(entry);

        // Only the audit event is new: the loaded Session itself is not changed.
        await sessionRepository.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        logger.UserSessionRevoked(user.Id, session.Id);
    }
}
