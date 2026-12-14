// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Abstractions;
using Authora.Core.Application.Audit;
using Authora.Core.Application.Exceptions;
using Authora.Core.Application.UserAttributes;
using Authora.Core.Domain.Exceptions;

using Microsoft.Extensions.Logging;

namespace Authora.Core.Application.Account.Profile;

/// <summary>
///     The Service for a signed-in User to set the custom User attributes they may edit
///     (<see cref="Domain.Entities.UserAttribute.IsUserEditable"/>).
/// </summary>
/// <remarks>
///     Recorded as <see cref="AuditEventTypes.Account.ProfileUpdated"/> with the Names of the changed attributes, never
///     their values. Applications get the new values with the next ID Token, UserInfo request, introspection or JWT
///     Access Token.
/// </remarks>
/// <param name="userRepository">An Instance of a IUserRepository to change the User.</param>
/// <param name="userAttributeValues">Validates and sets the values.</param>
/// <param name="auditLog">The audit log to record the change.</param>
/// <param name="logger">The Logger to record the change.</param>
public sealed class UpdateProfileAttributesService(
    IUserRepository userRepository,
    UserAttributeValues userAttributeValues,
    IAuditLog auditLog,
    ILogger<UpdateProfileAttributesService> logger)
{
    /// <summary>
    ///     Sets the values of the User's editable attributes.
    /// </summary>
    /// <param name="userId">Id of the signed-in User.</param>
    /// <param name="texts">The values as typed by the User, by attribute Name; empty removes a value.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns><see langword="true"/> if a value changed, <see langword="false"/> if all stayed the same.</returns>
    /// <exception cref="NotFoundException">Thrown when the User does not exist.</exception>
    /// <exception cref="ConflictException">Thrown when the User can no longer sign in, or was changed by another request at the same time.</exception>
    /// <exception cref="DomainValidationException">
    ///     Thrown when an attribute does not exist or the User may not edit it, or a value does not fit it.
    /// </exception>
    public async Task<bool> ExecuteAsync(
        Guid userId,
        IReadOnlyDictionary<string, string?> texts,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(texts);

        await using (var transaction = await userAttributeValues.BeginChangeAsync(cancellationToken))
        {
            var user = await userRepository.GetUserById(userId, cancellationToken)
                ?? throw new NotFoundException($"User '{userId}' was not found.");

            if (!user.CanSignIn)
            {
                throw new ConflictException("The User can no longer sign in.");
            }

            var changed = await userAttributeValues.SetTextsAsync(user, texts, cancellationToken);

            if (changed.Count == 0)
            {
                return false;
            }

            auditLog.Record(AuditEntry.ForUser(
                AuditEventTypes.Account.ProfileUpdated,
                user.Id,
                UserAttributeAuditDetails.Shorten(UserAttributeAuditDetails.ChangedValues(changed)!)));

            await userRepository.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        logger.ProfileUpdated(userId);

        return true;
    }
}
