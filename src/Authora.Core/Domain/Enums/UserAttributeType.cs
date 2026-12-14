// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

namespace Authora.Core.Domain.Enums;

/// <summary>
///     The type of the values of a <see cref="Entities.UserAttribute"/>, which decides how they are validated and how
///     the claim looks in JSON.
/// </summary>
public enum UserAttributeType
{
    /// <summary>
    ///     Text, a JSON string.
    /// </summary>
    String = 0,

    /// <summary>
    ///     A decimal number, a JSON number.
    /// </summary>
    Number = 1,

    /// <summary>
    ///     <see langword="true"/> or <see langword="false"/>, a JSON boolean.
    /// </summary>
    Boolean = 2,

    /// <summary>
    ///     A calendar date without time, a JSON string in the format <c>YYYY-MM-DD</c> (ISO 8601), like the
    ///     <c>birthdate</c> claim of OpenID Connect.
    /// </summary>
    Date = 3,

    /// <summary>
    ///     Several texts, a JSON array of strings.
    /// </summary>
    StringList = 4
}
