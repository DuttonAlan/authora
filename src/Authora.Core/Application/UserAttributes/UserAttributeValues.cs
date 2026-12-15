// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.Text.Json;

using Authora.Core.Abstractions;
using Authora.Core.Domain.Entities;
using Authora.Core.Domain.Exceptions;

namespace Authora.Core.Application.UserAttributes;

/// <summary>
///     Sets the values of custom User attributes, for administrators and for Users on their account page.
/// </summary>
/// <remarks>
///     Call <see cref="SetAsync"/> and <see cref="SetTextsAsync"/> in the transaction of <see cref="BeginChangeAsync"/>
///     and save the User before it is committed.
/// </remarks>
/// <param name="userAttributeRepository">An Instance of a IUserAttributeRepository to load the definitions.</param>
public sealed class UserAttributeValues(IUserAttributeRepository userAttributeRepository)
{
    /// <summary>
    ///     Maximum number of values in one request, and so also of definitions: the forms send all of them at most.
    /// </summary>
    public const int MaxCount = 100;

    /// <summary>
    ///     Begins the transaction to set values, or joins the one of the caller, see
    ///     <see cref="IUserAttributeRepository.BeginValueChangeAsync"/>.
    /// </summary>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>The transaction.</returns>
    public Task<ITransaction> BeginChangeAsync(CancellationToken cancellationToken = default)
        => userAttributeRepository.BeginValueChangeAsync(cancellationToken);

    /// <summary>
    ///     Sets values as JSON, as administrators send them to the admin API.
    /// </summary>
    /// <param name="user">The User to change.</param>
    /// <param name="values">The values by attribute Name; <c>null</c> removes a value.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>The attributes whose value changed.</returns>
    /// <exception cref="DomainValidationException">Thrown when an attribute does not exist, or a value does not fit it.</exception>
    public async Task<IReadOnlyList<UserAttribute>> SetAsync(
        User user,
        IReadOnlyDictionary<string, JsonElement> values,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(values);

        var attributes = await LoadAsync(values.Keys, userEditableOnly: false, cancellationToken);

        return [.. values.Where(entry => user.SetAttribute(attributes[entry.Key], entry.Value)).Select(entry => attributes[entry.Key])];
    }

    /// <summary>
    ///     Sets values as texts from a form, as Users send them from their account page. Only attributes that Users
    ///     may edit (<see cref="UserAttribute.IsUserEditable"/>) can be set.
    /// </summary>
    /// <param name="user">The User to change.</param>
    /// <param name="texts">The texts by attribute Name, see <see cref="UserAttribute.ParseText(string?)"/>; empty removes a value.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>The Names of the attributes whose value changed.</returns>
    /// <exception cref="DomainValidationException">
    ///     Thrown when an attribute does not exist or Users may not edit it, or a text does not fit it.
    /// </exception>
    public async Task<IReadOnlyList<string>> SetTextsAsync(
        User user,
        IReadOnlyDictionary<string, string?> texts,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(texts);

        var attributes = await LoadAsync(texts.Keys, userEditableOnly: true, cancellationToken);

        return [.. texts.Where(entry => user.SetAttributeText(attributes[entry.Key], entry.Value)).Select(entry => entry.Key)];
    }

    /// <summary>
    ///     The values of a User that have a definition, with the definitions ordered by Display Name, e.g. for the
    ///     admin API or the account page.
    /// </summary>
    /// <param name="user">The User.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>All definitions, each with the User's value or null.</returns>
    public async Task<IReadOnlyList<(UserAttribute Attribute, JsonElement? Value)>> GetAsync(
        User user,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);

        var attributes = await userAttributeRepository.GetAttributes(cancellationToken);

        return
        [
            .. attributes
                .OrderBy(attribute => attribute.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(attribute => attribute.Name, StringComparer.Ordinal)
                .Select(attribute => (attribute, user.Attributes.TryGetValue(attribute.Name, out var value) ? value : (JsonElement?)null))
        ];
    }

    /// <summary>
    ///     The values of a User that have a definition, by Name, ordered by Name.
    /// </summary>
    /// <param name="user">The User.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>The values.</returns>
    public async Task<IReadOnlyDictionary<string, JsonElement>> GetValuesAsync(User user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);

        if (user.Attributes.Count == 0)
        {
            return new SortedDictionary<string, JsonElement>(StringComparer.Ordinal);
        }

        var attributes = await userAttributeRepository.GetAttributesByNames([.. user.Attributes.Keys], cancellationToken);

        return new SortedDictionary<string, JsonElement>(
            attributes.ToDictionary(attribute => attribute.Name, attribute => user.Attributes[attribute.Name], StringComparer.Ordinal),
            StringComparer.Ordinal);
    }

    private async Task<Dictionary<string, UserAttribute>> LoadAsync(
        IEnumerable<string> names,
        bool userEditableOnly,
        CancellationToken cancellationToken)
    {
        var distinct = names.ToList();

        if (distinct.Count > MaxCount)
        {
            throw new DomainValidationException($"At most {MaxCount} attributes can be set at once.", "attributes");
        }

        var attributes = (await userAttributeRepository.GetAttributesByNames(distinct, cancellationToken))
            .ToDictionary(attribute => attribute.Name, StringComparer.Ordinal);

        foreach (var name in distinct)
        {
            if (!attributes.TryGetValue(name, out var attribute))
            {
                throw new DomainValidationException($"The User attribute '{name}' does not exist.", "attributes");
            }

            if (userEditableOnly && !attribute.IsUserEditable)
            {
                throw new DomainValidationException($"{attribute.DisplayName} can only be changed by an administrator.", "attributes");
            }
        }

        return attributes;
    }
}
