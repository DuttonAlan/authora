// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Abstractions;
using Authora.Core.Application.Authorization;
using Authora.Core.Application.Exceptions;

namespace Authora.Core.Application.Users.GetCurrent;

/// <summary>
///     The Service to get the signed-in User and their admin role, e.g. for the admin interface to show only what
///     the User may do.
/// </summary>
/// <remarks>
///     Only for display: every endpoint still checks the admin role itself, see <see cref="AdminRoleReader"/>.
/// </remarks>
/// <param name="userRepository">An Instance of a IUserRepository to load the User.</param>
/// <param name="emailSender">Tells whether email delivery is configured.</param>
/// <param name="policyRepository">The repository of the sign-in policy.</param>
public sealed class GetCurrentUserService(IUserRepository userRepository, IEmailSender emailSender, ISignInPolicyRepository policyRepository)
{
    /// <summary>
    ///     Gets the User and their admin role.
    /// </summary>
    /// <param name="userId">Id of the User of the Access Token.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>The User and their admin role.</returns>
    /// <exception cref="NotFoundException">Thrown when the User does not exist.</exception>
    public async Task<GetCurrentUserResponse> ExecuteAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var user = await userRepository.GetUntrackedUserById(userId, cancellationToken)
            ?? throw new NotFoundException($"User '{userId}' was not found.");

        return new GetCurrentUserResponse(
            user.Id,
            user.Email,
            user.FirstName,
            user.LastName,
            user.Role,
            emailSender.IsEnabled,
            (await policyRepository.GetCurrent(cancellationToken)).PasswordEnabled);
    }
}
