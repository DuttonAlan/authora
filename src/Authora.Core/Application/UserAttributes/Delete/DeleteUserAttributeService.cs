// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Abstractions;
using Authora.Core.Application.Audit;

using Microsoft.Extensions.Logging;

namespace Authora.Core.Application.UserAttributes.Delete;

/// <summary>
///     The Service to delete a custom User attribute.
/// </summary>
/// <remarks>
///     Removes the values of all Users and the release by Scopes in the same transaction, so applications stop
///     getting the claim with their next token or UserInfo request. JWT Access Tokens already issued keep it until
///     they expire.
/// </remarks>
/// <param name="userAttributeRepository">An Instance of a IUserAttributeRepository to delete the attribute.</param>
/// <param name="auditLog">The audit log to record the change.</param>
/// <param name="logger">The Logger to record the deletion.</param>
public sealed class DeleteUserAttributeService(
    IUserAttributeRepository userAttributeRepository,
    IAuditLog auditLog,
    ILogger<DeleteUserAttributeService> logger)
{
    /// <summary>
    ///     Deletes an attribute based on the Id. Does nothing if it does not exist.
    /// </summary>
    /// <param name="id">Id of the attribute.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>A Task that completes once the attribute is deleted.</returns>
    public async Task ExecuteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var attribute = await userAttributeRepository.GetAttributeById(id, cancellationToken);

        if (attribute is null)
        {
            return;
        }

        var scopes = (await userAttributeRepository.GetReleasingScopeNames(cancellationToken)).GetValueOrDefault(attribute.Id, []);
        int userCount;

        await using (var transaction = await userAttributeRepository.BeginDefinitionChangeAsync(cancellationToken))
        {
            userCount = await userAttributeRepository.RemoveValues(attribute.Name, cancellationToken);

            var released = scopes.Count == 0 ? "released by no Scope" : $"no longer released by '{string.Join(' ', scopes)}'";

            auditLog.Record(AuditEntry.ForUserAttribute(
                AuditEventTypes.UserAttributes.Deleted,
                attribute.Id,
                UserAttributeAuditDetails.Shorten($"Name '{attribute.Name}', removed from {userCount} User(s), {released}")));

            await userAttributeRepository.DeleteAttribute(attribute, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        logger.UserAttributeDeleted(attribute.Id, attribute.Name, userCount);
    }
}
