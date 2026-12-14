// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.Text.Json;

using Authora.Core.Application.Consents;
using Authora.Core.Application.Users;
using Authora.Core.Application.Users.GetSessions;
using Authora.Core.Domain.Enums;

namespace Authora.Core.Application.Account.ExportData;

/// <summary>
///     The data Authora keeps about a User, as they download it at <c>/account/data</c>. It holds no secrets and no
///     hashes: no password, codes, tokens, keys or the secret of the authenticator app.
/// </summary>
/// <param name="ExportedAt">When the export was made (UTC).</param>
/// <param name="Issuer">The address of the Authora the data comes from.</param>
/// <param name="Profile">The account itself.</param>
/// <param name="EmailHistory">The addresses Authora sent links to, as long as it keeps them.</param>
/// <param name="Roles">The Roles of the User, directly or through Groups.</param>
/// <param name="Groups">The Groups the User is a member of.</param>
/// <param name="ApiRoles">The API Roles of the User, directly or through Groups.</param>
/// <param name="Consents">The applications the User allowed access, with the Scopes.</param>
/// <param name="ExternalAccounts">The accounts at identity providers the User signs in with.</param>
/// <param name="Passkeys">The passkeys of the User.</param>
/// <param name="Authenticator">The authenticator app of the User, or null.</param>
/// <param name="RecoveryCodes">How many recovery codes the User has, or null if none.</param>
/// <param name="Sessions">The Sessions in which the User is signed in.</param>
/// <param name="AuditEvents">
///     The events of the audit log about the User or by them, up to <paramref name="ExportedAt"/>. Read from the
///     database while the export is written, so serialize it asynchronously and only once.
/// </param>
public sealed record AccountDataExport(
    DateTime ExportedAt,
    string Issuer,
    AccountDataProfile Profile,
    IReadOnlyList<AccountDataEmail> EmailHistory,
    IReadOnlyList<EffectiveRoleResponse> Roles,
    IReadOnlyList<UserGroupResponse> Groups,
    IReadOnlyList<EffectiveApiRoleResponse> ApiRoles,
    IReadOnlyList<ConsentResponse> Consents,
    IReadOnlyList<AccountDataExternalAccount> ExternalAccounts,
    IReadOnlyList<AccountDataPasskey> Passkeys,
    AccountDataAuthenticator? Authenticator,
    AccountDataRecoveryCodes? RecoveryCodes,
    IReadOnlyList<UserSessionResponse> Sessions,
    IAsyncEnumerable<AccountDataAuditEvent> AuditEvents);

/// <summary>
///     The account of a User.
/// </summary>
/// <param name="Id">Id of the User, also the <c>sub</c> of their ID Tokens.</param>
/// <param name="Email">The Email the User signs in with.</param>
/// <param name="EmailVerifiedAt">When the Email was confirmed (UTC), or null.</param>
/// <param name="FirstName">The First Name.</param>
/// <param name="LastName">The Last Name.</param>
/// <param name="Locale">The language the User chose, or null for the browser's.</param>
/// <param name="State">The state of the account.</param>
/// <param name="HasPassword">Whether the User has a password. The password itself is only stored as a hash and not exported.</param>
/// <param name="IsSelfRegistered">Whether the User created the account themselves.</param>
/// <param name="CreatedAt">When the account was created (UTC).</param>
/// <param name="ModifiedAt">When the account was last changed (UTC), or null.</param>
/// <param name="LastLoginAt">When the User last signed in (UTC), or null.</param>
/// <param name="Attributes">The values of the custom User attributes by Name, e.g. a department.</param>
public sealed record AccountDataProfile(
    Guid Id,
    string Email,
    DateTime? EmailVerifiedAt,
    string FirstName,
    string LastName,
    string? Locale,
    UserState State,
    bool HasPassword,
    bool IsSelfRegistered,
    DateTime CreatedAt,
    DateTime? ModifiedAt,
    DateTime? LastLoginAt,
    IReadOnlyDictionary<string, JsonElement> Attributes);

/// <summary>
///     A link Authora sent to an address of the User. Links are kept until the cleanup deletes them, a few days after
///     they expired or were used.
/// </summary>
/// <param name="Email">The address the link was sent to, in lower case.</param>
/// <param name="Purpose">What the link was for.</param>
/// <param name="SentAt">When it was sent (UTC).</param>
/// <param name="ExpiresAt">When it expires (UTC).</param>
/// <param name="UsedAt">When it was used or replaced (UTC), or null.</param>
public sealed record AccountDataEmail(string Email, EmailTokenPurpose Purpose, DateTime SentAt, DateTime ExpiresAt, DateTime? UsedAt);

/// <summary>
///     An account at an identity provider the User signs in with.
/// </summary>
/// <param name="Provider">The name of the identity provider.</param>
/// <param name="Subject">The Id of the account at the provider (its <c>sub</c>).</param>
/// <param name="Email">The address the provider reported, or null.</param>
/// <param name="LinkedAt">When the account was linked (UTC).</param>
/// <param name="LastUsedAt">When the User last signed in with it (UTC), or null.</param>
public sealed record AccountDataExternalAccount(string Provider, string Subject, string? Email, DateTime LinkedAt, DateTime? LastUsedAt);

/// <summary>
///     A passkey of the User, without its key.
/// </summary>
/// <param name="Name">The name the User gave it.</param>
/// <param name="IsBackedUp">Whether the passkey is synced, e.g. by a password manager.</param>
/// <param name="CreatedAt">When it was added (UTC).</param>
/// <param name="LastUsedAt">When it was last used (UTC), or null.</param>
public sealed record AccountDataPasskey(string Name, bool IsBackedUp, DateTime CreatedAt, DateTime? LastUsedAt);

/// <summary>
///     The authenticator app of the User, without its secret.
/// </summary>
/// <param name="CreatedAt">When the setup started (UTC).</param>
/// <param name="ConfirmedAt">When the setup was completed (UTC), or null if it was not.</param>
/// <param name="LastUsedAt">When a code was last used (UTC), or null.</param>
public sealed record AccountDataAuthenticator(DateTime CreatedAt, DateTime? ConfirmedAt, DateTime? LastUsedAt);

/// <summary>
///     The recovery codes of the User, without the codes, which are only stored as hashes.
/// </summary>
/// <param name="Total">How many were issued.</param>
/// <param name="Unused">How many still work.</param>
/// <param name="CreatedAt">When they were issued (UTC).</param>
public sealed record AccountDataRecoveryCodes(int Total, int Unused, DateTime CreatedAt);

/// <summary>
///     An event of the audit log about the User or by them.
/// </summary>
/// <remarks>
///     Of an event where someone else acted, e.g. an administrator, neither who it was nor their IP address is
///     included: that is their data.
/// </remarks>
/// <param name="Id">Id of the event.</param>
/// <param name="OccurredAt">When it occurred (UTC).</param>
/// <param name="Type">What happened, e.g. <c>account.sign-in</c>.</param>
/// <param name="Outcome">Whether it succeeded.</param>
/// <param name="Actor"><c>you</c>, <c>another-user</c>, <c>client</c> or <c>authora</c>.</param>
/// <param name="ActorClientId">The Client that acted, or null.</param>
/// <param name="IpAddress">The IP address of the request, or null.</param>
/// <param name="TargetType">The kind of object the event is about, or null.</param>
/// <param name="TargetId">The Id of the object, or null.</param>
/// <param name="Details">A short description, or null.</param>
public sealed record AccountDataAuditEvent(
    Guid Id,
    DateTime OccurredAt,
    string Type,
    AuditOutcome Outcome,
    string Actor,
    Guid? ActorClientId,
    string? IpAddress,
    string? TargetType,
    string? TargetId,
    string? Details);
