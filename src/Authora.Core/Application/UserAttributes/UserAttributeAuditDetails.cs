// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Domain.Entities;

namespace Authora.Core.Application.UserAttributes;

/// <summary>
///     Builds audit Details that name custom User attributes or the Scopes releasing them. Only Names, never values.
/// </summary>
internal static class UserAttributeAuditDetails
{
    /// <summary>
    ///     The Details for changed values: <c>Attributes: department, cost_center</c>.
    /// </summary>
    /// <param name="names">The Names of the attributes whose value changed.</param>
    /// <returns>The text, or null if no value changed.</returns>
    public static string? ChangedValues(IReadOnlyCollection<string> names)
    {
        return names.Count == 0 ? null : $"Attributes: {string.Join(", ", names.Order(StringComparer.Ordinal))}";
    }

    /// <summary>
    ///     Shortens the Details visibly to <see cref="AuditEvent.DetailsMaxLength"/>, because lists of Names can be
    ///     longer.
    /// </summary>
    /// <param name="details">The Details.</param>
    /// <returns>The Details, shortened if necessary.</returns>
    public static string Shorten(string details)
    {
        const string Shortened = "… (shortened)";

        return details.Length <= AuditEvent.DetailsMaxLength
            ? details
            : string.Concat(details.AsSpan(0, AuditEvent.DetailsMaxLength - Shortened.Length), Shortened);
    }
}
