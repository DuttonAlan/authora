// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.Text.Json;

using Authora.Core.Domain.Entities;

namespace Authora.Core.Abstractions;

/// <summary>
///     Stores the definitions of custom User attributes and reads the values the Scopes release.
/// </summary>
public interface IUserAttributeRepository
{
    /// <summary>
    ///     Begins a transaction, or joins the one of the caller, that holds the lock on the definitions exclusively
    ///     until it ends, to create or delete an attribute. It waits for the requests that set values, see
    ///     <see cref="BeginValueChangeAsync"/>.
    /// </summary>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>The transaction.</returns>
    public Task<ITransaction> BeginDefinitionChangeAsync(CancellationToken cancellationToken = default);

    /// <summary>
    ///     Begins a transaction, or joins the one of the caller, that holds the lock on the definitions shared until it
    ///     ends. Take it before loading the definitions to set values of a User, and save the values in it, so no
    ///     definition is deleted or replaced by one of the same Name in between.
    /// </summary>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>The transaction.</returns>
    public Task<ITransaction> BeginValueChangeAsync(CancellationToken cancellationToken = default);

    /// <summary>
    ///     Saves a new attribute, together with the changes staged in the DbContext (e.g. an audit event).
    /// </summary>
    /// <param name="attribute">The new attribute.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>A Task that completes once the attribute is saved.</returns>
    public Task CreateAttribute(UserAttribute attribute, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Gets an attribute to change it.
    /// </summary>
    /// <param name="id">Id of the attribute.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>The attribute, or null if it does not exist.</returns>
    public Task<UserAttribute?> GetAttributeById(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Gets all attributes, ordered by Name.
    /// </summary>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>All attributes.</returns>
    public Task<IReadOnlyList<UserAttribute>> GetAttributes(CancellationToken cancellationToken = default);

    /// <summary>
    ///     Gets the attributes with the given Names, e.g. to assign them to a Scope.
    /// </summary>
    /// <param name="names">The Names, case-sensitive.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>The attributes that exist; unknown Names are left out.</returns>
    public Task<IReadOnlyList<UserAttribute>> GetAttributesByNames(
        IReadOnlyCollection<string> names,
        CancellationToken cancellationToken = default);

    /// <summary>
    ///     Checks whether an attribute with the Name exists.
    /// </summary>
    /// <param name="name">The Name, case-sensitive.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>True if the Name is taken.</returns>
    public Task<bool> NameExists(string name, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Gets the Names of the Scopes that release each attribute.
    /// </summary>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>The Scope Names by the Id of the attribute, ordered; attributes no Scope releases are missing.</returns>
    public Task<IReadOnlyDictionary<Guid, IReadOnlyList<string>>> GetReleasingScopeNames(CancellationToken cancellationToken = default);

    /// <summary>
    ///     Gets the attributes that at least one of the Scopes releases.
    /// </summary>
    /// <param name="scopeNames">The Scope Names of a token.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>The released attributes, without duplicates.</returns>
    public Task<IReadOnlyList<UserAttribute>> GetReleasedAttributes(
        IReadOnlyCollection<string> scopeNames,
        CancellationToken cancellationToken = default);

    /// <summary>
    ///     Gets the attributes that at least one of the Scopes releases and that the Client of a token may receive: all
    ///     of them for a first-party Client, otherwise those in the Consent of the User. An attribute a Scope started to
    ///     release after the User approved it is left out until the User approves it too.
    /// </summary>
    /// <param name="scopeNames">The Scope Names of a token.</param>
    /// <param name="userId">Id of the User of the token.</param>
    /// <param name="clientId">Id of the Client the token was issued to.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>The attributes, without duplicates.</returns>
    public Task<IReadOnlyList<UserAttribute>> GetAttributesReleasedToClient(
        IReadOnlyCollection<string> scopeNames,
        Guid userId,
        Guid clientId,
        CancellationToken cancellationToken = default);

    /// <summary>
    ///     Counts the Users who have a value of an attribute.
    /// </summary>
    /// <param name="name">The Name of the attribute.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>The number of Users.</returns>
    public Task<int> CountUsersWithValue(string name, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Reads the values of a User that the Scopes release to a Client, see <see cref="GetAttributesReleasedToClient"/>.
    ///     A User who cannot sign in has none.
    /// </summary>
    /// <param name="userId">Id of the User.</param>
    /// <param name="clientId">Id of the Client the token was issued to.</param>
    /// <param name="scopeNames">The Scope Names of a token.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>The values by claim name; attributes without a value are left out.</returns>
    public Task<IReadOnlyDictionary<string, JsonElement>> GetReleasedValuesOfUser(
        Guid userId,
        Guid clientId,
        IReadOnlyCollection<string> scopeNames,
        CancellationToken cancellationToken = default);

    /// <summary>
    ///     Removes the values stored under a Name from all Users, right away. Call it in a transaction together with
    ///     the change of the attribute, e.g. its deletion, or before creating one, so a new attribute never inherits
    ///     old values.
    /// </summary>
    /// <param name="name">The Name of the attribute.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>The number of Users who had a value.</returns>
    public Task<int> RemoveValues(string name, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Deletes an attribute and its release by Scopes, together with the changes staged in the DbContext (e.g. an
    ///     audit event).
    /// </summary>
    /// <param name="attribute">The attribute to delete.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>A Task that completes once the attribute is deleted.</returns>
    public Task DeleteAttribute(UserAttribute attribute, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Saves the changes to tracked attributes.
    /// </summary>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>A Task that completes once the changes are saved.</returns>
    public Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
