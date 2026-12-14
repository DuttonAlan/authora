// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Abstractions;
using Authora.Core.Domain.Entities;
using Authora.Core.Domain.Exceptions;

namespace Authora.Core.Application.Scopes;

/// <summary>
///     Resolves the Names of the custom User attributes a Scope should release.
/// </summary>
internal static class ReleasedAttributeNames
{
    /// <summary>
    ///     Maximum number of attributes in one request.
    /// </summary>
    public const int MaxCount = 100;

    /// <summary>
    ///     Loads the attributes with the Names.
    /// </summary>
    /// <param name="userAttributeRepository">The repository of the attributes.</param>
    /// <param name="names">The Names, case-sensitive.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>The attributes.</returns>
    /// <exception cref="DomainValidationException">Thrown when there are too many Names, or an attribute does not exist.</exception>
    public static async Task<IReadOnlyList<UserAttribute>> ResolveAsync(
        IUserAttributeRepository userAttributeRepository,
        IReadOnlyList<string> names,
        CancellationToken cancellationToken)
    {
        var distinct = names.Select(name => name?.Trim() ?? string.Empty).Distinct(StringComparer.Ordinal).ToList();

        if (distinct.Count > MaxCount)
        {
            throw new DomainValidationException($"A Scope can release at most {MaxCount} User attributes.", "releasedAttributes");
        }

        if (distinct.Count == 0)
        {
            return [];
        }

        var attributes = await userAttributeRepository.GetAttributesByNames(distinct, cancellationToken);

        var unknown = distinct.FirstOrDefault(name => attributes.All(attribute => attribute.Name != name));

        if (unknown is not null)
        {
            throw new DomainValidationException($"The User attribute '{unknown}' does not exist.", "releasedAttributes");
        }

        return attributes;
    }

    /// <summary>
    ///     Formats the released attributes for the audit log.
    /// </summary>
    /// <param name="scope">The Scope, with its released attributes loaded.</param>
    /// <returns>The text.</returns>
    public static string Format(Scope scope)
    {
        return scope.ReleasedAttributes.Count == 0
            ? "releases no User attributes"
            : $"releases '{string.Join(' ', scope.ReleasedAttributes.Select(attribute => attribute.Name).Order(StringComparer.Ordinal))}'";
    }
}
