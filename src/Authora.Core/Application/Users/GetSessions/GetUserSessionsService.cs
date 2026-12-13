// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Abstractions;
using Authora.Core.Application.Account;
using Authora.Core.Application.Exceptions;

using Microsoft.Extensions.Options;

namespace Authora.Core.Application.Users.GetSessions;

/// <summary>
///     The Service to list where a User is signed in: for the User on the account page and for administrators.
/// </summary>
/// <param name="userRepository">An Instance of a IUserRepository to check that the User exists.</param>
/// <param name="sessionRepository">An Instance of a ISessionRepository to load the Sessions and their Clients.</param>
/// <param name="timeProvider">The TimeProvider to tell which Sessions are still active.</param>
/// <param name="options">The sign-in settings with the idle timeout of Sessions.</param>
public sealed class GetUserSessionsService(
    IUserRepository userRepository,
    ISessionRepository sessionRepository,
    TimeProvider timeProvider,
    IOptions<SignInOptions> options)
{
    /// <summary>
    ///     Gets the Sessions of a User that can still be used, the most recently used first. Ended Sessions, e.g.
    ///     signed out, expired or unused for longer than the idle timeout, are not listed.
    /// </summary>
    /// <param name="userId">Id of the User.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>The active Sessions of the User, or an empty list.</returns>
    /// <exception cref="NotFoundException">Thrown when the User does not exist.</exception>
    public async Task<IReadOnlyList<UserSessionResponse>> ExecuteAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        _ = await userRepository.GetUserById(userId, cancellationToken)
            ?? throw new NotFoundException($"User '{userId}' was not found.");

        var sessions = await sessionRepository.GetActiveSessionsOfUser(
            userId,
            timeProvider.GetUtcNow().UtcDateTime,
            options.Value.SessionIdleTimeout,
            cancellationToken);

        var clients = (await sessionRepository.GetClientsOfSessions([.. sessions.Select(session => session.Id)], cancellationToken))
            .ToLookup(client => client.SessionId);

        return [.. sessions.Select(session => new UserSessionResponse(
            session.Id,
            session.Browser,
            session.OperatingSystem,
            session.IpAddress,
            session.CreatedAt,
            session.AuthenticatedAt,
            session.LastActivityAt,
            session.ExpiresAt,
            session.AuthenticationMethods,
            [.. clients[session.Id].Select(client => new SessionClientResponse(client.ClientId, client.ClientName))]))];
    }
}
