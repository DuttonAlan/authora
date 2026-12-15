// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Domain.Entities;
using Authora.Core.Domain.Enums;

namespace Authora.Core.Application.UserAttributes;

/// <summary>
///     Represents the definition of a custom User attribute.
/// </summary>
/// <param name="Id" example="0199d1a2-7c3e-7b4a-9f10-4c963f66afa6">Id of the attribute.</param>
/// <param name="Name" example="department">Unique Name of the attribute, which is also the name of its claim.</param>
/// <param name="DisplayName" example="Department">Human-readable Name, shown on the account page and in the admin interface.</param>
/// <param name="Description" example="The department you work in.">Description, shown as help on the account page, or null if it has none.</param>
/// <param name="Type" example="String">The type of the values: String, Number, Boolean, Date (YYYY-MM-DD) or StringList.</param>
/// <param name="Pattern" example="[A-Z]{2}-\d{4}">Regular expression (.NET syntax) that a text, or each entry of a list, must match as a whole, or null.</param>
/// <param name="MaxLength" example="50">Maximum length of a text, or of each entry of a list, or null for the limit of 1000 characters.</param>
/// <param name="IsUserEditable" example="true">Whether Users may set the value themselves on their account page.</param>
/// <param name="Scopes">Names of the Scopes that release the attribute as a claim, ordered.</param>
/// <param name="CreatedAt">Point in time (UTC) when the attribute was created.</param>
/// <param name="ModifiedAt">Point in time (UTC) when the attribute was last modified, or null if it was never modified.</param>
public sealed record UserAttributeResponse(
    Guid Id,
    string Name,
    string DisplayName,
    string? Description,
    UserAttributeType Type,
    string? Pattern,
    int? MaxLength,
    bool IsUserEditable,
    IReadOnlyList<string> Scopes,
    DateTime CreatedAt,
    DateTime? ModifiedAt)
{
    /// <summary>
    ///     The number of Users who have a value. Only in the details of one attribute, null in the list.
    /// </summary>
    /// <example>42</example>
    public int? UserCount { get; init; }

    /// <summary>
    ///     Creates the response for an attribute.
    /// </summary>
    /// <param name="attribute">The attribute.</param>
    /// <param name="scopes">The Names of the Scopes that release it.</param>
    /// <returns>The response.</returns>
    public static UserAttributeResponse From(UserAttribute attribute, IReadOnlyList<string> scopes)
    {
        ArgumentNullException.ThrowIfNull(attribute);

        return new UserAttributeResponse(
            attribute.Id,
            attribute.Name,
            attribute.DisplayName,
            attribute.Description,
            attribute.Type,
            attribute.Pattern,
            attribute.MaxLength,
            attribute.IsUserEditable,
            scopes,
            attribute.CreatedAt,
            attribute.ModifiedAt);
    }
}
