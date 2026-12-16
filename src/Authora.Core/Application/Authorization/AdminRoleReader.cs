// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Abstractions;
using Authora.Core.Domain.Enums;

namespace Authora.Core.Application.Authorization;

/// <summary>
///     Reads the admin role of a User from the database, so a changed role takes effect on the next request.
/// </summary>
/// <param name="userRepository">An Instance of a IUserRepository to load the User.</param>
public sealed class AdminRoleReader(IUserRepository userRepository)
{
    /// <summary>
    ///     Gets the admin role of a User.
    /// </summary>
    /// <param name="userId">Id of the User.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>The admin role, or null if the User has none, does not exist or cannot sign in.</returns>
    public async Task<AdminRole?> GetRoleAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await userRepository.GetUntrackedUserById(userId, cancellationToken);

        return user is { CanSignIn: true } ? user.Role : null;
    }
}
