// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Abstractions;

namespace Authora.Core.Application.UserAttributes.GetAll;

/// <summary>
///     The Service to get the definitions of all custom User attributes.
/// </summary>
/// <param name="userAttributeRepository">An Instance of a IUserAttributeRepository to get the attributes.</param>
public sealed class GetAllUserAttributesService(IUserAttributeRepository userAttributeRepository)
{
    /// <summary>
    ///     Gets all attributes ordered by their Name.
    /// </summary>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>All attributes.</returns>
    public async Task<IReadOnlyList<UserAttributeResponse>> ExecuteAsync(CancellationToken cancellationToken = default)
    {
        var attributes = await userAttributeRepository.GetAttributes(cancellationToken);
        var scopes = await userAttributeRepository.GetReleasingScopeNames(cancellationToken);

        return attributes
            .Select(attribute => UserAttributeResponse.From(attribute, scopes.GetValueOrDefault(attribute.Id, [])))
            .ToList();
    }
}
