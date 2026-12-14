// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Abstractions;
using Authora.Core.Application.Audit;
using Authora.Core.Application.Exceptions;
using Authora.Core.Application.UserAttributes;
using Authora.Core.Domain.Entities;
using Authora.Core.Domain.Exceptions;

using Microsoft.Extensions.Logging;

namespace Authora.Core.Application.Scopes.Create;

/// <summary>
///     The Service to create a new Scope.
/// </summary>
/// <param name="scopeRepository">An Instance of a IScopeRepository to create a new Scope.</param>
/// <param name="userAttributeRepository">An Instance of a IUserAttributeRepository to find the attributes the Scope releases.</param>
/// <param name="auditLog">The audit log to record the change.</param>
/// <param name="logger">The Logger to record the creation.</param>
public sealed class CreateScopeService(
    IScopeRepository scopeRepository,
    IUserAttributeRepository userAttributeRepository,
    IAuditLog auditLog,
    ILogger<CreateScopeService> logger)
{
    /// <summary>
    ///     Creates a new Scope.
    /// </summary>
    /// <param name="request">The request to create the Scope.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>The Id of the created Scope.</returns>
    /// <exception cref="ConflictException">Thrown when the Name is already used by another Scope.</exception>
    /// <exception cref="DomainValidationException">Thrown when a value is invalid, or a released attribute does not exist.</exception>
    public async Task<Guid> ExecuteAsync(
        CreateScopeRequest request,
        CancellationToken cancellationToken = default)
    {
        var scope = Scope.Create(request.Name, request.DisplayName, request.Description);

        if (await scopeRepository.NameExists(scope.Name, cancellationToken))
        {
            throw new ConflictException("The Name is already used by another Scope.");
        }

        var details = $"Name '{scope.Name}'";

        if (request.ReleasedAttributes is { Count: > 0 } names)
        {
            scope.SetReleasedAttributes(await ReleasedAttributeNames.ResolveAsync(userAttributeRepository, names, cancellationToken));
            details = UserAttributeAuditDetails.Shorten($"{details}, {ReleasedAttributeNames.Format(scope)}");
        }

        auditLog.Record(AuditEntry.ForScope(AuditEventTypes.Scopes.Created, scope.Id, details));

        await scopeRepository.CreateScope(scope, cancellationToken);

        logger.ScopeCreated(scope.Id, scope.Name);

        return scope.Id;
    }
}
