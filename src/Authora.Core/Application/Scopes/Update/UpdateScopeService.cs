// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Abstractions;
using Authora.Core.Application.Audit;
using Authora.Core.Application.Exceptions;
using Authora.Core.Application.UserAttributes;
using Authora.Core.Domain.Exceptions;

using Microsoft.Extensions.Logging;

namespace Authora.Core.Application.Scopes.Update;

/// <summary>
///     The Service to update an existing Scope.
/// </summary>
/// <remarks>
///     A change of the released attributes takes effect with the next ID Token, UserInfo request, introspection or JWT
///     Access Token; JWT Access Tokens already issued keep their claims until they expire. A third-party Client gets an
///     added attribute only after the User approved it: the next authorization request asks for consent again.
/// </remarks>
/// <param name="scopeRepository">An Instance of a IScopeRepository to update a Scope.</param>
/// <param name="userAttributeRepository">An Instance of a IUserAttributeRepository to find the attributes the Scope releases.</param>
/// <param name="auditLog">The audit log to record the change.</param>
/// <param name="logger">The Logger to record the update.</param>
public sealed class UpdateScopeService(
    IScopeRepository scopeRepository,
    IUserAttributeRepository userAttributeRepository,
    IAuditLog auditLog,
    ILogger<UpdateScopeService> logger)
{
    /// <summary>
    ///     Updates the Display Name, Description and released attributes of an existing Scope.
    /// </summary>
    /// <param name="id">Id of the Scope.</param>
    /// <param name="request">The request to update the Scope.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>A Task that completes once the Scope is updated.</returns>
    /// <exception cref="NotFoundException">Thrown when the Scope does not exist.</exception>
    /// <exception cref="DomainValidationException">Thrown when a value is invalid, or a released attribute does not exist.</exception>
    public async Task ExecuteAsync(
        Guid id,
        UpdateScopeRequest request,
        CancellationToken cancellationToken = default)
    {
        var scope = await scopeRepository.GetScopeById(id, cancellationToken)
            ?? throw new NotFoundException($"Scope '{id}' was not found.");

        if (request.DisplayName is not null)
        {
            scope.SetDisplayName(request.DisplayName);
        }

        if (request.Description is not null)
        {
            scope.SetDescription(request.Description);
        }

        var details = $"Name '{scope.Name}'";

        if (request.ReleasedAttributes is not null
            && scope.SetReleasedAttributes(await ReleasedAttributeNames.ResolveAsync(userAttributeRepository, request.ReleasedAttributes, cancellationToken)))
        {
            details = UserAttributeAuditDetails.Shorten($"{details}, now {ReleasedAttributeNames.Format(scope)}");
        }

        auditLog.Record(AuditEntry.ForScope(AuditEventTypes.Scopes.Updated, scope.Id, details));

        await scopeRepository.SaveChangesAsync(cancellationToken);

        logger.ScopeUpdated(scope.Id, scope.Name);
    }
}
