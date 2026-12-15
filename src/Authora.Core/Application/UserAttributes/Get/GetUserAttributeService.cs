// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Abstractions;

namespace Authora.Core.Application.UserAttributes.Get;

/// <summary>
///     The Service to get the definition of a custom User attribute.
/// </summary>
/// <param name="userAttributeRepository">An Instance of a IUserAttributeRepository to get the attribute.</param>
public sealed class GetUserAttributeService(IUserAttributeRepository userAttributeRepository)
{
    /// <summary>
    ///     Gets an attribute based on the Id.
    /// </summary>
    /// <param name="id">Id of the attribute.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>The attribute, or null if it does not exist.</returns>
    public async Task<UserAttributeResponse?> ExecuteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var attribute = await userAttributeRepository.GetAttributeById(id, cancellationToken);

        if (attribute is null)
        {
            return null;
        }

        var scopes = await userAttributeRepository.GetReleasingScopeNames(cancellationToken);

        return UserAttributeResponse.From(attribute, scopes.GetValueOrDefault(attribute.Id, [])) with
        {
            UserCount = await userAttributeRepository.CountUsersWithValue(attribute.Name, cancellationToken)
        };
    }
}
