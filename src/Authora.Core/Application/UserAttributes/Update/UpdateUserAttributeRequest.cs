// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.ComponentModel.DataAnnotations;

using Authora.Core.Domain.Entities;

namespace Authora.Core.Application.UserAttributes.Update;

/// <summary>
///     Represents the request to change a custom User attribute. Name and type cannot be changed.
/// </summary>
/// <param name="DisplayName" example="Department">New human-readable Name, or null to leave it unchanged.</param>
/// <param name="Description" example="The department you work in.">New Description, null to leave it unchanged, or an empty string to remove it.</param>
/// <param name="Pattern" example="[A-Z]{2}-\d{4}">New regular expression, null to leave it unchanged, or an empty string to remove it. Only for String and StringList.</param>
/// <param name="MaxLength" example="50">New maximum length from 1 to 1000, null to leave it unchanged, or 0 to remove it. Only for String and StringList.</param>
/// <param name="IsUserEditable" example="true">Whether Users may set the value themselves, or null to leave it unchanged. Turning it off keeps the values Users entered, unless <c>clearValues</c> is set.</param>
/// <param name="ClearValues" example="false">Whether to remove the stored values from all Users, also those an administrator set. Only for an attribute that Users may not edit, or together with <c>isUserEditable</c> <c>false</c>.</param>
public sealed record UpdateUserAttributeRequest(
    [StringLength(UserAttribute.DisplayNameMaxLength, MinimumLength = 1)] string? DisplayName = null,
    [StringLength(UserAttribute.DescriptionMaxLength)] string? Description = null,
    [StringLength(UserAttribute.PatternMaxLength)] string? Pattern = null,
    [Range(0, UserAttribute.ValueMaxLength)] int? MaxLength = null,
    bool? IsUserEditable = null,
    bool ClearValues = false);
