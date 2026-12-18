// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Abstractions;
using Authora.Core.Application.Audit;
using Authora.Core.Application.Email;
using Authora.Core.Application.Exceptions;
using Authora.Core.Application.Mfa;
using Authora.Core.Application.Users;
using Authora.Core.Application.Users.Delete;
using Authora.Core.Domain.Entities;

using Microsoft.Extensions.Logging;

namespace Authora.Core.Application.Account.DeleteAccount;

/// <summary>
///     The Service for a signed-in User to delete their own account.
/// </summary>
/// <remarks>
///     <para>
///         Deleting cannot be undone, so it needs a fresh authentication: a sign-in within
///         <see cref="SignInOptions.RecentAuthenticationWindow"/>, with a second factor if the User has one (a step-up
///         completes it for the Session), and the User types their Email to confirm. It is only offered while the
///         registration policy allows it (<see cref="RegistrationPolicy.AllowAccountDeletion"/>), and the last
///         administrator cannot delete themselves.
///     </para>
///     <para>
///         The deletion is the one of an administrator, see <see cref="UserDeletion"/>: the User is anonymized, their
///         Sessions, Grants and Consents revoked, and their linked accounts, passkeys,
///         authenticator app and recovery codes removed. A notice goes to the address the account had, so its owner
///         notices if someone else did it.
///     </para>
/// </remarks>
/// <param name="userRepository">An Instance of a IUserRepository to take the lock and save the User.</param>
/// <param name="mfaRepository">An Instance of a IMfaRepository to lock the second factors of the User while they are checked.</param>
/// <param name="secondFactorGuard">Loads the User and the Session and tells whether the Session must step up first.</param>
/// <param name="policyRepository">Tells whether Users may delete their account.</param>
/// <param name="userDeletion">The steps of the deletion.</param>
/// <param name="emailComposer">Builds the notice.</param>
/// <param name="emailQueue">Sends the notice in the background.</param>
/// <param name="emailSender">Tells whether email delivery is configured.</param>
/// <param name="timeProvider">The TimeProvider for the recent authentication and the revocation.</param>
/// <param name="auditLog">The audit log to record the deletion.</param>
/// <param name="logger">The Logger to record the deletion.</param>
public sealed class DeleteAccountService(
    IUserRepository userRepository,
    IMfaRepository mfaRepository,
    SecondFactorChangeGuard secondFactorGuard,
    IRegistrationPolicyRepository policyRepository,
    UserDeletion userDeletion,
    EmailComposer emailComposer,
    IEmailQueue emailQueue,
    IEmailSender emailSender,
    TimeProvider timeProvider,
    IAuditLog auditLog,
    ILogger<DeleteAccountService> logger)
{
    /// <summary>
    ///     Tells whether the User can delete their account in the Session now, or what they must do first.
    /// </summary>
    /// <param name="userId">Id of the signed-in User.</param>
    /// <param name="sessionId">Id of the Session of the browser.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>
    ///     <see cref="DeleteAccountResult.Available"/>, or why not: <see cref="DeleteAccountResult.SessionEnded"/>,
    ///     <see cref="DeleteAccountResult.Disabled"/>, <see cref="DeleteAccountResult.SignInRequired"/>,
    ///     <see cref="DeleteAccountResult.StepUpRequired"/> or <see cref="DeleteAccountResult.LastAdministrator"/>.
    /// </returns>
    public async Task<DeleteAccountResult> CheckAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken = default)
    {
        var (result, user, _) = await EvaluateAsync(userId, sessionId, cancellationToken);

        if (result != DeleteAccountResult.Available)
        {
            return result;
        }

        // Shown before the form; checked again under the lock when the User confirms.
        try
        {
            await AdministratorGuard.EnsureNotLastAdministratorAsync(userRepository, user!, cancellationToken);
        }
        catch (ConflictException)
        {
            return DeleteAccountResult.LastAdministrator;
        }

        return DeleteAccountResult.Available;
    }

    /// <summary>
    ///     Deletes the account of the signed-in User, if the Session may and the confirmation is their Email.
    /// </summary>
    /// <param name="userId">Id of the signed-in User.</param>
    /// <param name="sessionId">Id of the Session of the browser.</param>
    /// <param name="confirmation">What the User typed to confirm: their Email, case ignored.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns><see cref="DeleteAccountResult.Deleted"/>, or why the account was not deleted.</returns>
    /// <exception cref="ConflictException">Thrown when the User is the last administrator, or was changed by another request at the same time.</exception>
    public async Task<DeleteAccountResult> ExecuteAsync(
        Guid userId,
        Guid sessionId,
        string? confirmation,
        CancellationToken cancellationToken = default)
    {
        // The lock of every change of an admin role: no other administrator can lose theirs while this one is checked.
        await using var transaction = await userRepository.BeginPrivilegeChangeAsync(cancellationToken);

        // Taken before the second factors are checked and held until the commit: setting up an authenticator app or a
        // passkey does not change the User, so its version would not stop a deletion that checked before the setup.
        await using var mfaTransaction = await mfaRepository.BeginMfaChangeAsync(userId, cancellationToken);

        var (result, user, session) = await EvaluateAsync(userId, sessionId, cancellationToken);

        if (result != DeleteAccountResult.Available)
        {
            return result;
        }

        if (string.IsNullOrWhiteSpace(confirmation)
            || !string.Equals(User.Normalize(confirmation), user!.NormalizedEmail, StringComparison.Ordinal))
        {
            return DeleteAccountResult.WrongConfirmation;
        }

        await AdministratorGuard.EnsureNotLastAdministratorAsync(userRepository, user, cancellationToken);

        var now = timeProvider.GetUtcNow().UtcDateTime;

        // Taken before the User is anonymized: the notice goes to the address, with the name and in the language the account had.
        var notice = EmailContents.AccountDeleted(user, now);

        await userDeletion.DeleteAsync(user, now, cancellationToken);

        auditLog.Record(AuditEntry.ForUser(AuditEventTypes.Users.SelfDeleted, user.Id, $"Session {session!.Id}"));

        await userRepository.SaveChangesAsync(cancellationToken);

        // In the transaction, so the notice is sent if and only if the account is deleted.
        var noticeQueued = !emailSender.IsEnabled
            || await emailQueue.TryEnqueueAsync(
                await emailComposer.ComposeAsync(notice, cancellationToken),
                IEmailQueue.NoticeLifetime,
                cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        await userDeletion.CompleteAsync(user.Id, cancellationToken);

        logger.AccountDeleted(user.Id, session.Id);

        if (!noticeQueued)
        {
            logger.AccountDeletionNoticeNotQueued(user.Id);
        }

        return DeleteAccountResult.Deleted;
    }

    private async Task<(DeleteAccountResult Result, User? User, Session? Session)> EvaluateAsync(
        Guid userId,
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        // Checks that the Session is still valid, and whether the User has a second factor the Session lacks.
        var context = await secondFactorGuard.CheckAsync(userId, sessionId, cancellationToken);

        if (context.User is not { } user || context.Session is not { } session)
        {
            return (DeleteAccountResult.SessionEnded, null, null);
        }

        if (!(await policyRepository.GetCurrent(cancellationToken)).AllowAccountDeletion)
        {
            return (DeleteAccountResult.Disabled, user, session);
        }

        if (timeProvider.GetUtcNow().UtcDateTime - session.AuthenticatedAt > SignInOptions.RecentAuthenticationWindow)
        {
            return (DeleteAccountResult.SignInRequired, user, session);
        }

        if (context.NeedsStepUp)
        {
            return (DeleteAccountResult.StepUpRequired, user, session);
        }

        return (DeleteAccountResult.Available, user, session);
    }
}

/// <summary>
///     The outcome of <see cref="DeleteAccountService"/>.
/// </summary>
public enum DeleteAccountResult
{
    /// <summary>
    ///     The account was deleted.
    /// </summary>
    Deleted = 0,

    /// <summary>
    ///     The User can delete their account in this Session now.
    /// </summary>
    Available = 1,

    /// <summary>
    ///     The registration policy does not let Users delete their account.
    /// </summary>
    Disabled = 2,

    /// <summary>
    ///     The Session is no longer valid, e.g. because it was revoked or the User can no longer sign in.
    /// </summary>
    SessionEnded = 3,

    /// <summary>
    ///     The User signed in too long ago and signs in again first.
    /// </summary>
    SignInRequired = 4,

    /// <summary>
    ///     The User has a second factor the Session lacks, which they complete first.
    /// </summary>
    StepUpRequired = 5,

    /// <summary>
    ///     What the User typed is not their Email.
    /// </summary>
    WrongConfirmation = 6,

    /// <summary>
    ///     The User is the last administrator who can sign in, so they cannot delete their account.
    /// </summary>
    LastAdministrator = 7
}
