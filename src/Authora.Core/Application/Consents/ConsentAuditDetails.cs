// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Domain;
using Authora.Core.Domain.Entities;

namespace Authora.Core.Application.Consents;

/// <summary>
///     Builds the Details of the Consent audit events, which end with a list of Scopes or User attributes.
/// </summary>
internal static class ConsentAuditDetails
{
    /// <summary>
    ///     Shortens the Details visibly to <see cref="AuditEvent.DetailsMaxLength"/>, because the lists can be
    ///     longer.
    /// </summary>
    /// <param name="details">The Details, with a list in quotes at the end.</param>
    /// <returns>The Details, shortened if necessary.</returns>
    public static string Shorten(string details)
    {
        return TextCut.Shorten(details, AuditEvent.DetailsMaxLength, "…' (shortened)");
    }
}
