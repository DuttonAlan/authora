// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Abstractions;
using Authora.Core.Application.Exceptions;
using Authora.Core.Domain.Enums;

namespace Authora.Core.Application.Authorization;

/// <summary>
///     Starts a change by an administrator and checks under the privilege lock that the caller still is one.
/// </summary>
/// <remarks>
///     The admin API checks the role before the request runs, but the caller can lose it while the request waits, e.g. for
///     the breach check of a password or for the lock. Every change of an admin role holds the same lock, so the role
///     checked here stays valid until the transaction ends.
/// </remarks>
/// <param name="userRepository">An Instance of a IUserRepository to take the lock.</param>
/// <param name="adminRoleReader">Reads the current admin role of the caller.</param>
/// <param name="actorAccessor">Provides the caller of the current request.</param>
public sealed class AdminChangeGuard(
    IUserRepository userRepository,
    AdminRoleReader adminRoleReader,
    IAuditActorAccessor actorAccessor)
{
    /// <summary>
    ///     Starts the transaction that holds the privilege lock, see
    ///     <see cref="IUserRepository.BeginPrivilegeChangeAsync"/>, and checks the caller. Load what is changed after this
    ///     call.
    /// </summary>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>The transaction, which holds the lock.</returns>
    /// <exception cref="ForbiddenException">Thrown when the caller is no administrator, or there is no signed-in User.</exception>
    public async Task<ITransaction> BeginChangeAsync(CancellationToken cancellationToken = default)
    {
        var transaction = await userRepository.BeginPrivilegeChangeAsync(cancellationToken);

        try
        {
            if (actorAccessor.Current.UserId is not { } callerId
                || await adminRoleReader.GetRoleAsync(callerId, cancellationToken) != AdminRole.Administrator)
            {
                throw new ForbiddenException("Only an administrator can make this change.");
            }
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }

        return transaction;
    }
}
