// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Abstractions;
using Authora.Core.Application.Audit;
using Authora.Core.Application.Consents.GetAll;
using Authora.Core.Application.Mfa;
using Authora.Core.Application.OAuth;
using Authora.Core.Application.Users.GetApiRoles;
using Authora.Core.Application.Users.GetGroups;
using Authora.Core.Application.Users.GetRoles;
using Authora.Core.Application.Users.GetSessions;
using Authora.Core.Application.UserAttributes;
using Authora.Core.Domain.Entities;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Authora.Core.Application.Account.ExportData;

/// <summary>
///     The Service for a signed-in User to download the data Authora keeps about them (right of access and to data
///     portability).
/// </summary>
/// <remarks>
///     The export shows where and when the User signed in, so it needs the same fresh authentication as deleting the
///     account: a sign-in within <see cref="SignInOptions.RecentAuthenticationWindow"/>, with a second factor if the
///     User has one. It holds no secrets or hashes, see <see cref="AccountDataExport"/>. Reading it is recorded in the audit
///     log, so the User and administrators see when it was made.
/// </remarks>
/// <param name="secondFactorGuard">Loads the User and the Session and tells whether the Session must step up first.</param>
/// <param name="emailTokenRepository">The links sent to the User, with their addresses.</param>
/// <param name="externalIdentityRepository">The linked accounts at identity providers.</param>
/// <param name="providerRepository">The names of the identity providers.</param>
/// <param name="passkeyRepository">The passkeys.</param>
/// <param name="mfaRepository">The authenticator app and the recovery codes.</param>
/// <param name="auditEventRepository">The events of the audit log about the User or by them.</param>
/// <param name="getRolesService">The Roles of the User.</param>
/// <param name="getGroupsService">The Groups of the User.</param>
/// <param name="getApiRolesService">The API Roles of the User.</param>
/// <param name="getConsentsService">The Consents of the User.</param>
/// <param name="getSessionsService">The active Sessions of the User.</param>
/// <param name="userAttributeValues">The values of the custom User attributes.</param>
/// <param name="timeProvider">The TimeProvider for the time of the export and the recent authentication.</param>
/// <param name="signInOptions">The sign-in settings with the window of a recent authentication.</param>
/// <param name="oauthOptions">The Issuer, named in the export.</param>
/// <param name="auditLog">The audit log to record the export.</param>
/// <param name="logger">The Logger to record the export.</param>
public sealed class ExportAccountDataService(
    SecondFactorChangeGuard secondFactorGuard,
    IEmailTokenRepository emailTokenRepository,
    IExternalIdentityRepository externalIdentityRepository,
    IIdentityProviderRepository providerRepository,
    IPasskeyRepository passkeyRepository,
    IMfaRepository mfaRepository,
    IAuditEventRepository auditEventRepository,
    GetUserRolesService getRolesService,
    GetUserGroupsService getGroupsService,
    GetUserApiRolesService getApiRolesService,
    GetUserConsentsService getConsentsService,
    GetUserSessionsService getSessionsService,
    UserAttributeValues userAttributeValues,
    TimeProvider timeProvider,
    IOptions<SignInOptions> signInOptions,
    IOptions<OAuthOptions> oauthOptions,
    IAuditLog auditLog,
    ILogger<ExportAccountDataService> logger)
{
    /// <summary>
    ///     The value of <see cref="AccountDataAuditEvent.Actor"/> for events the User acted in.
    /// </summary>
    public const string ActorYou = "you";

    /// <summary>
    ///     The value of <see cref="AccountDataAuditEvent.Actor"/> for events another User acted in, e.g. an administrator.
    /// </summary>
    public const string ActorAnotherUser = "another-user";

    /// <summary>
    ///     The value of <see cref="AccountDataAuditEvent.Actor"/> for events a Client acted in without a User.
    /// </summary>
    public const string ActorClient = "client";

    /// <summary>
    ///     The value of <see cref="AccountDataAuditEvent.Actor"/> for events without an actor, e.g. sign-ins and the
    ///     work of Authora itself.
    /// </summary>
    public const string ActorAuthora = "authora";

    /// <summary>
    ///     Tells whether the User can download their data in the Session now, or what they must do first.
    /// </summary>
    /// <param name="userId">Id of the signed-in User.</param>
    /// <param name="sessionId">Id of the Session of the browser.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>The status.</returns>
    public async Task<ExportAccountDataStatus> CheckAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken = default)
        => (await EvaluateAsync(userId, sessionId, cancellationToken)).Status;

    /// <summary>
    ///     Collects the data of the signed-in User.
    /// </summary>
    /// <param name="userId">Id of the signed-in User.</param>
    /// <param name="sessionId">Id of the Session of the browser.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>The data, or null and why the Session may not download it.</returns>
    public async Task<(ExportAccountDataStatus Status, AccountDataExport? Export)> ExecuteAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken = default)
    {
        var (status, user, session) = await EvaluateAsync(userId, sessionId, cancellationToken);

        if (status != ExportAccountDataStatus.Available || user is null || session is null)
        {
            return (status, null);
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;

        var emailTokens = await emailTokenRepository.GetEmailTokensOfUser(user.Id, cancellationToken);
        var identities = await externalIdentityRepository.GetIdentitiesOfUser(user.Id, cancellationToken);
        var providers = identities.Count == 0
            ? []
            : (await providerRepository.GetProviders(enabledOnly: false, cancellationToken)).ToDictionary(provider => provider.Id, provider => provider.Name);
        var passkeys = await passkeyRepository.GetPasskeys(user.Id, cancellationToken);
        var authenticator = await mfaRepository.GetTotpAuthenticator(user.Id, cancellationToken);
        var recoveryCodes = await mfaRepository.GetRecoveryCodes(user.Id, cancellationToken);

        var export = new AccountDataExport(
            now,
            oauthOptions.Value.Issuer,
            new AccountDataProfile(
                user.Id,
                user.Email,
                user.EmailVerifiedAt,
                user.FirstName,
                user.LastName,
                user.Locale,
                user.State,
                user.PasswordHash is not null,
                user.IsSelfRegistered,
                user.CreatedAt,
                user.ModifiedAt,
                user.LastLoginAt,
                await userAttributeValues.GetValuesAsync(user, cancellationToken)),
            [.. emailTokens.Select(token => new AccountDataEmail(token.NormalizedEmail, token.Purpose, token.CreatedAt, token.ExpiresAt, token.ConsumedAt))],
            await getRolesService.ExecuteAsync(user.Id, cancellationToken),
            await getGroupsService.ExecuteAsync(user.Id, cancellationToken),
            await getApiRolesService.ExecuteAsync(user.Id, cancellationToken),
            await getConsentsService.ExecuteAsync(user.Id, cancellationToken),
            [.. identities.Select(identity => new AccountDataExternalAccount(
                providers.GetValueOrDefault(identity.ProviderId) ?? "Unknown provider",
                identity.Subject,
                identity.Email,
                identity.CreatedAt,
                identity.LastUsedAt))],
            [.. passkeys.Select(passkey => new AccountDataPasskey(passkey.Name, passkey.IsBackedUp, passkey.CreatedAt, passkey.LastUsedAt))],
            authenticator is null ? null : new AccountDataAuthenticator(authenticator.CreatedAt, authenticator.ConfirmedAt, authenticator.LastUsedAt),
            recoveryCodes.Count == 0
                ? null
                : new AccountDataRecoveryCodes(recoveryCodes.Count, recoveryCodes.Count(code => code.UsedAt is null), recoveryCodes.Min(code => code.CreatedAt)),
            await getSessionsService.ExecuteAsync(user.Id, cancellationToken),
            // Up to now, so the event of this download, recorded below, is not part of it.
            auditEventRepository.GetEventsOfUser(user.Id, now, cancellationToken).Select(auditEvent => ToExport(auditEvent, user.Id)));

        await auditLog.RecordNowAsync(AuditEntry.ForUser(AuditEventTypes.Users.DataExported, user.Id, $"Session {session.Id}"), cancellationToken);

        logger.AccountDataExported(user.Id, session.Id);

        return (ExportAccountDataStatus.Available, export);
    }

    private async Task<(ExportAccountDataStatus Status, User? User, Session? Session)> EvaluateAsync(
        Guid userId,
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        // Checks that the Session is still valid, and whether the User has a second factor the Session lacks.
        var context = await secondFactorGuard.CheckAsync(userId, sessionId, cancellationToken);

        if (context.User is not { } user || context.Session is not { } session)
        {
            return (ExportAccountDataStatus.SessionEnded, null, null);
        }

        if (timeProvider.GetUtcNow().UtcDateTime - session.AuthenticatedAt > signInOptions.Value.RecentAuthenticationWindow)
        {
            return (ExportAccountDataStatus.SignInRequired, user, session);
        }

        return (context.NeedsStepUp ? ExportAccountDataStatus.StepUpRequired : ExportAccountDataStatus.Available, user, session);
    }

    private static AccountDataAuditEvent ToExport(AuditEvent auditEvent, Guid userId)
    {
        var actor = auditEvent.ActorUserId switch
        {
            { } actorId when actorId == userId => ActorYou,
            not null => ActorAnotherUser,
            null when auditEvent.ActorClientId is not null => ActorClient,
            _ => ActorAuthora
        };

        return new AccountDataAuditEvent(
            auditEvent.Id,
            auditEvent.OccurredAt,
            auditEvent.Type,
            auditEvent.Outcome,
            actor,
            auditEvent.ActorClientId,
            // The address of another User who acted, e.g. an administrator, is their data, not this User's.
            actor == ActorAnotherUser ? null : auditEvent.IpAddress,
            auditEvent.TargetType,
            auditEvent.TargetId,
            auditEvent.Details);
    }
}

/// <summary>
///     Whether a User can download their data in a Session, see <see cref="ExportAccountDataService"/>.
/// </summary>
public enum ExportAccountDataStatus
{
    /// <summary>
    ///     The User can download their data in this Session now.
    /// </summary>
    Available = 0,

    /// <summary>
    ///     The Session is no longer valid, e.g. because it was revoked or the User can no longer sign in.
    /// </summary>
    SessionEnded = 1,

    /// <summary>
    ///     The User signed in too long ago and signs in again first.
    /// </summary>
    SignInRequired = 2,

    /// <summary>
    ///     The User has a second factor the Session lacks, which they complete first.
    /// </summary>
    StepUpRequired = 3
}
