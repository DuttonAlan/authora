// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

namespace Authora.Core.Application.Users.GetSessions;

/// <summary>
///     A Session of a User that can still be used: where and how the User signed in, and which Clients received tokens
///     in it.
/// </summary>
/// <param name="Id">Id of the Session.</param>
/// <param name="Browser">The browser, parsed from the <c>User-Agent</c> at sign-in, e.g. <c>Firefox</c>; null if it is not known, e.g. for Sessions from before devices were recorded.</param>
/// <param name="OperatingSystem">The operating system of the browser, e.g. <c>Windows</c>; null if it is not known.</param>
/// <param name="IpAddress">The IP address of the sign-in, or null if it is not known.</param>
/// <param name="CreatedAt">When the User signed in (UTC).</param>
/// <param name="AuthenticatedAt">When the User last authenticated in the Session (UTC): the sign-in or a later step-up.</param>
/// <param name="LastActivityAt">When the Session was last used (UTC).</param>
/// <param name="ExpiresAt">When the Session ends regardless of activity (UTC). It ends earlier if it stays unused for the idle timeout.</param>
/// <param name="AuthenticationMethods">The authentication methods the User completed in the Session (RFC 8176), e.g. <c>pwd</c>.</param>
/// <param name="Clients">The Clients that received tokens in the Session, ordered by Name.</param>
public sealed record UserSessionResponse(
    Guid Id,
    string? Browser,
    string? OperatingSystem,
    string? IpAddress,
    DateTime CreatedAt,
    DateTime AuthenticatedAt,
    DateTime LastActivityAt,
    DateTime ExpiresAt,
    IReadOnlyList<string> AuthenticationMethods,
    IReadOnlyList<SessionClientResponse> Clients);
