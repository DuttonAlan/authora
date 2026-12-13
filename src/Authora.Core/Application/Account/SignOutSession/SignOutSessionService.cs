// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Abstractions;
using Authora.Core.Application.Account.Sessions;
using Authora.Core.Application.Audit;

using Microsoft.Extensions.Logging;

namespace Authora.Core.Application.Account.SignOutSession;

/// <summary>
///     The Service for a signed-in User to end their Session on another device, e.g. a lost phone or a shared computer.
/// </summary>
/// <remarks>
///     Like a sign-out there, the Grants approved in the Session are revoked with it, and Clients with a
///     Back-Channel Logout URI that received tokens in it are notified, see <see cref="SessionRevoker"/>. The Session the
///     User acts in stays; see <see cref="SignOutOtherSessions.SignOutOtherSessionsService"/> for all other Sessions.
/// </remarks>
/// <param name="sessionRepository">An Instance of a ISessionRepository to find the Session.</param>
/// <param name="sessionRevoker">Revokes the Session and its Grants and notifies its Clients.</param>
/// <param name="timeProvider">The TimeProvider for the revocation time.</param>
/// <param name="auditLog">The audit log to record the revocation.</param>
/// <param name="logger">The Logger to record the revocation.</param>
public sealed class SignOutSessionService(
    ISessionRepository sessionRepository,
    SessionRevoker sessionRevoker,
    TimeProvider timeProvider,
    IAuditLog auditLog,
    ILogger<SignOutSessionService> logger)
{
    /// <summary>
    ///     Ends another Session of the User.
    /// </summary>
    /// <param name="userId">Id of the signed-in User.</param>
    /// <param name="currentSessionId">Id of the Session the User acts in.</param>
    /// <param name="sessionId">Id of the Session to end.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>Whether the Session ended; a Session of another User counts as not existing.</returns>
    public async Task<SignOutSessionResult> ExecuteAsync(
        Guid userId,
        Guid currentSessionId,
        Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        if (sessionId == currentSessionId)
        {
            return SignOutSessionResult.CurrentSession;
        }

        var session = await sessionRepository.GetSessionById(sessionId, cancellationToken);

        if (session is null || session.UserId != userId)
        {
            return SignOutSessionResult.NotFound;
        }

        await using var transaction = await sessionRevoker.BeginAsync(cancellationToken);

        // Of concurrent sign-outs, only one revokes the Session and records the event.
        if (!await sessionRevoker.RevokeSessionAsync(userId, session.Id, timeProvider.GetUtcNow().UtcDateTime, cancellationToken))
        {
            return SignOutSessionResult.SignedOut;
        }

        auditLog.Record(AuditEntry.ForUser(
            AuditEventTypes.Sessions.Revoked,
            userId,
            $"Session {session.Id}, signed out by the User in Session {currentSessionId}"));

        // Only the audit event is new: the loaded Session itself is not changed.
        await sessionRepository.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        logger.OtherSessionSignedOut(userId, session.Id, currentSessionId);

        return SignOutSessionResult.SignedOut;
    }
}
