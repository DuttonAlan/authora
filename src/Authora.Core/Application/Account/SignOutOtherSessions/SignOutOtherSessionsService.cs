// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Abstractions;
using Authora.Core.Application.Account.Sessions;
using Authora.Core.Application.Audit;

using Microsoft.Extensions.Logging;

namespace Authora.Core.Application.Account.SignOutOtherSessions;

/// <summary>
///     The Service for a signed-in User to end all their Sessions except the one they act in (<i>Sign out all other
///     devices</i>).
/// </summary>
/// <remarks>
///     Like a sign-out on each device, the Grants approved in the ended Sessions are revoked with them, and Clients
///     with a Back-Channel Logout URI that received tokens in them are notified, see <see cref="SessionRevoker"/>. Unlike
///     a password change, the Security Stamp stays, so Grants approved in the current Session keep working.
/// </remarks>
/// <param name="sessionRepository">An Instance of a ISessionRepository to save the audit events.</param>
/// <param name="sessionRevoker">Revokes the Sessions and their Grants and notifies their Clients.</param>
/// <param name="timeProvider">The TimeProvider for the revocation time.</param>
/// <param name="auditLog">The audit log to record the revocations.</param>
/// <param name="logger">The Logger to record the revocations.</param>
public sealed class SignOutOtherSessionsService(
    ISessionRepository sessionRepository,
    SessionRevoker sessionRevoker,
    TimeProvider timeProvider,
    IAuditLog auditLog,
    ILogger<SignOutOtherSessionsService> logger)
{
    /// <summary>
    ///     Ends all other Sessions of the User that have not ended yet.
    /// </summary>
    /// <param name="userId">Id of the signed-in User.</param>
    /// <param name="currentSessionId">Id of the Session the User acts in, which stays.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>The number of Sessions that ended.</returns>
    public async Task<int> ExecuteAsync(
        Guid userId,
        Guid currentSessionId,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await sessionRevoker.BeginAsync(cancellationToken);

        var sessionIds = await sessionRevoker.RevokeSessionsOfUserAsync(
            userId,
            currentSessionId,
            timeProvider.GetUtcNow().UtcDateTime,
            cancellationToken);

        if (sessionIds.Count == 0)
        {
            return 0;
        }

        // One event per Session, like ending them one by one.
        foreach (var sessionId in sessionIds)
        {
            auditLog.Record(AuditEntry.ForUser(
                AuditEventTypes.Sessions.Revoked,
                userId,
                $"Session {sessionId}, signed out with all other devices by the User in Session {currentSessionId}"));
        }

        await sessionRepository.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        logger.OtherSessionsSignedOut(userId, sessionIds.Count, currentSessionId);

        return sessionIds.Count;
    }
}
