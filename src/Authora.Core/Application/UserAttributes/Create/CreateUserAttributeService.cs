// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Abstractions;
using Authora.Core.Application.Audit;
using Authora.Core.Application.Exceptions;
using Authora.Core.Domain.Entities;
using Authora.Core.Domain.Exceptions;

using Microsoft.Extensions.Logging;

namespace Authora.Core.Application.UserAttributes.Create;

/// <summary>
///     The Service to define a custom User attribute.
/// </summary>
/// <remarks>
///     A new attribute has no values and is released by no Scope: values are set per User, and a Scope releases it
///     once it lists the attribute.
/// </remarks>
/// <param name="userAttributeRepository">An Instance of a IUserAttributeRepository to create the attribute.</param>
/// <param name="auditLog">The audit log to record the change.</param>
/// <param name="logger">The Logger to record the creation.</param>
public sealed class CreateUserAttributeService(
    IUserAttributeRepository userAttributeRepository,
    IAuditLog auditLog,
    ILogger<CreateUserAttributeService> logger)
{
    /// <summary>
    ///     Defines a custom User attribute.
    /// </summary>
    /// <param name="request">The request to create the attribute.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>The Id of the created attribute.</returns>
    /// <exception cref="ConflictException">Thrown when the Name is already used by another attribute, or <see cref="UserAttributeValues.MaxCount"/> attributes are defined.</exception>
    /// <exception cref="DomainValidationException">Thrown when a value is invalid, or the Name is reserved.</exception>
    public async Task<Guid> ExecuteAsync(
        CreateUserAttributeRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var attribute = UserAttribute.Create(
            request.Name,
            request.DisplayName,
            request.Type ?? throw new DomainValidationException("The type is required.", nameof(request.Type)));

        attribute.SetDescription(request.Description);
        attribute.SetPattern(request.Pattern);
        attribute.SetMaxLength(request.MaxLength);
        attribute.SetUserEditable(request.IsUserEditable);

        await using (var transaction = await userAttributeRepository.BeginDefinitionChangeAsync(cancellationToken))
        {
            if (await userAttributeRepository.NameExists(attribute.Name, cancellationToken))
            {
                throw new ConflictException("The Name is already used by another User attribute.");
            }

            // The forms send all values at once, and one request sets at most this many.
            if ((await userAttributeRepository.GetAttributes(cancellationToken)).Count >= UserAttributeValues.MaxCount)
            {
                throw new ConflictException($"At most {UserAttributeValues.MaxCount} User attributes can be defined.");
            }

            // Values left behind by an earlier attribute with this Name were validated for other rules.
            await userAttributeRepository.RemoveValues(attribute.Name, cancellationToken);

            auditLog.Record(AuditEntry.ForUserAttribute(
                AuditEventTypes.UserAttributes.Created,
                attribute.Id,
                $"Name '{attribute.Name}', type {attribute.Type}, {(attribute.IsUserEditable ? "editable by Users" : "only editable by administrators")}"));

            await userAttributeRepository.CreateAttribute(attribute, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        logger.UserAttributeCreated(attribute.Id, attribute.Name);

        return attribute.Id;
    }
}
