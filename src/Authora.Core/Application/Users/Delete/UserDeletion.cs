// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Abstractions;
using Authora.Core.Application.Account.Sessions;
using Authora.Core.Domain.Entities;
using Authora.Core.Domain.Enums;

namespace Authora.Core.Application.Users.Delete;

/// <summary>
///     The steps of deleting a User, shared by the deletion by an administrator (<see cref="DeleteUserService"/>) and
///     by the User themselves (<see cref="Account.DeleteAccount.DeleteAccountService"/>).
/// </summary>
/// <remarks>
///     This is a soft delete: the User is set to <see cref="UserState.Deleted"/> and kept for history, with the Email
///     and Name anonymized, so the Email can be used by a new User. The Security Stamp is rotated, so all Sessions and
///     Refresh Tokens of the User become invalid. The Sessions and their Grants are revoked, and their Clients notified
///     (back-channel logout). The Consents, the authenticator app, the recovery codes, the passkeys and the linked
///     accounts at identity providers of the User are deleted.
/// </remarks>
/// <param name="consentRepository">An Instance of a IConsentRepository to delete the Consents of the User.</param>
/// <param name="mfaRepository">An Instance of a IMfaRepository to delete the authenticator app and recovery codes of the User.</param>
/// <param name="passkeyRepository">An Instance of a IPasskeyRepository to delete the passkeys of the User.</param>
/// <param name="externalIdentityRepository">An Instance of a IExternalIdentityRepository to delete the linked accounts of the User.</param>
/// <param name="sessionRevoker">Revokes the Sessions of the User and their Grants and notifies their Clients.</param>
public sealed class UserDeletion(
    IConsentRepository consentRepository,
    IMfaRepository mfaRepository,
    IPasskeyRepository passkeyRepository,
    IExternalIdentityRepository externalIdentityRepository,
    SessionRevoker sessionRevoker)
{
    /// <summary>
    ///     Deletes the User and what belongs to them, without saving.
    /// </summary>
    /// <remarks>
    ///     Call it in the transaction of <see cref="IUserRepository.BeginPrivilegeChangeAsync"/>, after the checks,
    ///     then save, commit and call <see cref="CompleteAsync"/>. The Consents are deleted in that transaction, so only
    ///     together with the User.
    /// </remarks>
    /// <param name="user">The tracked User, not yet deleted.</param>
    /// <param name="now">The current point in time (UTC), for the revocation.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>A Task that completes once the deletion is staged.</returns>
    public async Task DeleteAsync(User user, DateTime now, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);

        await consentRepository.DeleteConsentsOfUser(user.Id, cancellationToken);

        // The secret of the authenticator app, the recovery codes and the passkeys are of no use any more. The lock joins the
        // transaction of the caller, so no setup, new recovery codes or passkeys are saved meanwhile.
        await using var mfaTransaction = await mfaRepository.BeginMfaChangeAsync(user.Id, cancellationToken);

        if (await mfaRepository.GetTotpAuthenticator(user.Id, cancellationToken) is { } authenticator)
        {
            mfaRepository.RemoveTotpAuthenticator(authenticator);
        }

        mfaRepository.RemoveRecoveryCodes(await mfaRepository.GetRecoveryCodes(user.Id, cancellationToken));
        passkeyRepository.RemovePasskeys(await passkeyRepository.GetPasskeys(user.Id, cancellationToken));

        // The linked accounts at identity providers are of no use any more, and can then be linked to another User.
        externalIdentityRepository.RemoveIdentities(await externalIdentityRepository.GetIdentitiesOfUser(user.Id, cancellationToken));

        user.MarkDeleted();

        await sessionRevoker.RevokeSessionsOfUserAsync(user.Id, exceptSessionId: null, now, cancellationToken);
    }

    /// <summary>
    ///     Finishes the deletion after the commit.
    /// </summary>
    /// <remarks>
    ///     An approval that was running in the meantime may have saved a Consent after the first deletion, so they are
    ///     deleted again. One saved after this point is deleted by the approval itself, because it checks the User after
    ///     saving.
    /// </remarks>
    /// <param name="userId">Id of the deleted User.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>A Task that completes once the Consents are deleted.</returns>
    public Task CompleteAsync(Guid userId, CancellationToken cancellationToken = default)
        => consentRepository.DeleteConsentsOfUser(userId, cancellationToken);
}
