// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.ComponentModel.DataAnnotations;

using Authora.Core.Domain.Entities;
using Authora.Core.Domain.Enums;

namespace Authora.Core.Application.UserAttributes.Create;

/// <summary>
///     Represents the request to define a custom User attribute.
/// </summary>
/// <param name="Name" example="department">Unique, case-sensitive Name of the attribute, which is also the name of its claim. Printable ASCII without spaces, '"' and '\', like a Scope Name, and not a claim of OpenID Connect, OAuth or Authora (e.g. sub, email, roles, groups). Cannot be changed later.</param>
/// <param name="DisplayName" example="Department">Human-readable Name, shown on the account page and in the admin interface.</param>
/// <param name="Type" example="String">The type of the values: String, Number, Boolean, Date (YYYY-MM-DD) or StringList. Cannot be changed later.</param>
/// <param name="Description" example="The department you work in.">Optional Description, shown as help on the account page.</param>
/// <param name="Pattern" example="[A-Z]{2}-\d{4}">Optional regular expression (.NET syntax) that a text, or each entry of a list, must match as a whole. Only for String and StringList.</param>
/// <param name="MaxLength" example="50">Optional maximum length of a text, or of each entry of a list, from 1 to 1000. Only for String and StringList.</param>
/// <param name="IsUserEditable" example="false">Whether Users may set the value themselves on their account page. Default false: only administrators can.</param>
public sealed record CreateUserAttributeRequest(
    [Required, StringLength(UserAttribute.NameMaxLength, MinimumLength = 1), RegularExpression(Scope.NamePattern)] string Name,
    [Required, StringLength(UserAttribute.DisplayNameMaxLength, MinimumLength = 1)] string DisplayName,
    [Required] UserAttributeType? Type,
    [StringLength(UserAttribute.DescriptionMaxLength)] string? Description = null,
    [StringLength(UserAttribute.PatternMaxLength)] string? Pattern = null,
    [Range(1, UserAttribute.ValueMaxLength)] int? MaxLength = null,
    bool IsUserEditable = false);
