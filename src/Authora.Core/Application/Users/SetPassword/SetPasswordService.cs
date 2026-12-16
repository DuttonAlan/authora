// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Abstractions;
using Authora.Core.Application.Account.Sessions;
using Authora.Core.Application.Audit;
using Authora.Core.Application.Authorization;
using Authora.Core.Application.Exceptions;
using Authora.Core.Domain.Exceptions;

using Microsoft.Extensions.Logging;

namespace Authora.Core.Application.Users.SetPassword;

/// <summary>
///     The Service for an administrator to set the password of a User.
/// </summary>
/// <param name="userRepository">An Instance of a IUserRepository to change the User.</param>
/// <param name="passwordHasher">The hasher for the new password.</param>
/// <param name="breachedPasswordGuard">Refuses passwords known from a data breach.</param>
/// <param name="sessionRevoker">Revokes the Sessions of the User and their Grants and notifies their Clients.</param>
/// <param name="timeProvider">The TimeProvider for the revocation time.</param>
/// <param name="adminChangeGuard">Takes the privilege lock and checks that the caller is still an administrator.</param>
/// <param name="auditLog">The audit log to record the change.</param>
/// <param name="logger">The Logger to record the change.</param>
public sealed class SetPasswordService(
    IUserRepository userRepository,
    IPasswordHasher passwordHasher,
    BreachedPasswordGuard breachedPasswordGuard,
    SessionRevoker sessionRevoker,
    TimeProvider timeProvider,
    AdminChangeGuard adminChangeGuard,
    IAuditLog auditLog,
    ILogger<SetPasswordService> logger)
{
    /// <summary>
    ///     Sets a new password. This rotates the Security Stamp, which ends all Sessions and invalidates all tokens
    ///     of the User. The Sessions are revoked explicitly, so their Clients are notified (back-channel logout).
    /// </summary>
    /// <param name="id">Id of the User.</param>
    /// <param name="request">The request with the new password.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>A Task that completes once the password is set.</returns>
    /// <exception cref="NotFoundException">Thrown when the User does not exist.</exception>
    /// <exception cref="ConflictException">Thrown when the User is deleted.</exception>
    /// <exception cref="DomainValidationException">Thrown when the password does not follow the <see cref="PasswordPolicy"/> or is known from a data breach.</exception>
    /// <exception cref="ForbiddenException">Thrown when the caller is no longer an administrator.</exception>
    public async Task ExecuteAsync(
        Guid id,
        SetPasswordRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        PasswordPolicy.ThrowIfInvalid(request.Password, nameof(request));

        var entry = AuditEntry.ForUser(AuditEventTypes.Users.PasswordSet, id);

        // Checked twice: here, so that an unknown User causes no request to the breach check, and again under the lock.
        // Loaded without tracking, so the second check does not see the values of the first.
        var target = await userRepository.GetUntrackedUserById(id, cancellationToken)
            ?? throw new NotFoundException($"User '{id}' was not found.");

        DeletedUserGuard.EnsureNotDeleted(target);

        // Before the transaction, whose lock would make other changes wait for the check.
        await breachedPasswordGuard.ThrowIfBreachedAsync(request.Password, nameof(request), cancellationToken);

        await using var transaction = await adminChangeGuard.BeginChangeAsync(cancellationToken);

        var user = await userRepository.GetUserById(id, cancellationToken)
            ?? throw new NotFoundException($"User '{id}' was not found.");

        DeletedUserGuard.EnsureNotDeleted(user);

        user.SetPasswordHash(passwordHasher.Hash(request.Password));

        await sessionRevoker.RevokeSessionsOfUserAsync(user.Id, exceptSessionId: null, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);

        auditLog.Record(entry);

        await userRepository.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        logger.PasswordSet(user.Id);
    }
}
