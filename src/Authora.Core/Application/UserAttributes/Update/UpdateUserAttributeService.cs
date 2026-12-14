// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Abstractions;
using Authora.Core.Application.Audit;
using Authora.Core.Application.Exceptions;
using Authora.Core.Domain.Exceptions;

using Microsoft.Extensions.Logging;

namespace Authora.Core.Application.UserAttributes.Update;

/// <summary>
///     The Service to change a custom User attribute.
/// </summary>
/// <remarks>
///     A new Pattern or maximum length applies to values set afterwards; values already stored stay, because they
///     were valid when they were set.
/// </remarks>
/// <param name="userAttributeRepository">An Instance of a IUserAttributeRepository to change the attribute.</param>
/// <param name="auditLog">The audit log to record the change.</param>
/// <param name="logger">The Logger to record the change.</param>
public sealed class UpdateUserAttributeService(
    IUserAttributeRepository userAttributeRepository,
    IAuditLog auditLog,
    ILogger<UpdateUserAttributeService> logger)
{
    /// <summary>
    ///     Changes an attribute.
    /// </summary>
    /// <param name="id">Id of the attribute.</param>
    /// <param name="request">The request to change the attribute.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>A Task that completes once the attribute is changed.</returns>
    /// <exception cref="NotFoundException">Thrown when the attribute does not exist.</exception>
    /// <exception cref="DomainValidationException">Thrown when a value is invalid.</exception>
    public async Task ExecuteAsync(
        Guid id,
        UpdateUserAttributeRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var attribute = await userAttributeRepository.GetAttributeById(id, cancellationToken)
            ?? throw new NotFoundException($"User attribute '{id}' was not found.");

        var fields = new List<string>();

        if (request.DisplayName is not null)
        {
            attribute.SetDisplayName(request.DisplayName);
            fields.Add("Display Name");
        }

        if (request.Description is not null)
        {
            attribute.SetDescription(request.Description);
            fields.Add("Description");
        }

        if (request.Pattern is not null)
        {
            attribute.SetPattern(request.Pattern);
            fields.Add("Pattern");
        }

        if (request.MaxLength is { } maxLength)
        {
            attribute.SetMaxLength(maxLength == 0 ? null : maxLength);
            fields.Add("Maximum length");
        }

        if (request.IsUserEditable is { } isUserEditable)
        {
            attribute.SetUserEditable(isUserEditable);
            fields.Add(isUserEditable ? "editable by Users" : "only editable by administrators");
        }

        auditLog.Record(AuditEntry.ForUserAttribute(
            AuditEventTypes.UserAttributes.Updated,
            attribute.Id,
            fields.Count == 0 ? $"Name '{attribute.Name}'" : $"Name '{attribute.Name}', {string.Join(", ", fields)}"));

        await userAttributeRepository.SaveChangesAsync(cancellationToken);

        logger.UserAttributeUpdated(attribute.Id, attribute.Name);
    }
}
