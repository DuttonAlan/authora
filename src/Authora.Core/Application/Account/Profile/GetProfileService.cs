// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Abstractions;
using Authora.Core.Application.Exceptions;
using Authora.Core.Application.UserAttributes;
using Authora.Core.Domain.Entities;
using Authora.Core.Domain.Enums;

namespace Authora.Core.Application.Account.Profile;

/// <summary>
///     The Service for the account page of a signed-in User: their name and Email as they can change them.
/// </summary>
/// <param name="userRepository">An Instance of a IUserRepository to load the User.</param>
/// <param name="userAttributeValues">Reads the custom User attributes of the User.</param>
public sealed class GetProfileService(IUserRepository userRepository, UserAttributeValues userAttributeValues)
{
    /// <summary>
    ///     Gets the profile of the User.
    /// </summary>
    /// <param name="userId">Id of the signed-in User.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>The name, Email, custom attributes and how the User signs in.</returns>
    /// <exception cref="NotFoundException">Thrown when the User does not exist.</exception>
    public async Task<ProfileResponse> ExecuteAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await userRepository.GetUserById(userId, cancellationToken)
            ?? throw new NotFoundException($"User '{userId}' was not found.");

        // The User sees what they may change, and what an administrator set for them.
        var attributes = (await userAttributeValues.GetAsync(user, cancellationToken))
            .Where(entry => entry.Attribute.IsUserEditable || entry.Value is not null)
            .Select(entry => new ProfileAttribute(
                entry.Attribute.Name,
                entry.Attribute.DisplayName,
                entry.Attribute.Description,
                entry.Attribute.Type,
                entry.Attribute.MaxLength ?? UserAttribute.ValueMaxLength,
                entry.Attribute.IsUserEditable,
                UserAttribute.FormatText(entry.Value)))
            .ToList();

        return new ProfileResponse(
            user.FirstName,
            user.LastName,
            user.Email,
            user.EmailVerifiedAt,
            user.HasPassword,
            user.CreatedAt,
            user.Locale,
            attributes);
    }
}

/// <summary>
///     The profile of a User, as the account page shows it.
/// </summary>
/// <param name="FirstName">First Name of the User.</param>
/// <param name="LastName">Last Name of the User.</param>
/// <param name="Email">Email of the User.</param>
/// <param name="EmailVerifiedAt">When the User confirmed the Email (UTC), or null if not yet.</param>
/// <param name="HasPassword">Whether the User has a password, which a change of the Email needs.</param>
/// <param name="CreatedAt">When the User was created (UTC).</param>
/// <param name="Locale">The language the User chose, e.g. <c>de</c>, or null.</param>
/// <param name="Attributes">
///     The custom User attributes the User may change, and those an administrator set a value for, ordered by Display
///     Name.
/// </param>
public sealed record ProfileResponse(
    string FirstName,
    string LastName,
    string Email,
    DateTime? EmailVerifiedAt,
    bool HasPassword,
    DateTime CreatedAt,
    string? Locale,
    IReadOnlyList<ProfileAttribute> Attributes);

/// <summary>
///     A custom User attribute on the account page.
/// </summary>
/// <param name="Name">The Name of the attribute, which the form sends back.</param>
/// <param name="DisplayName">The label.</param>
/// <param name="Description">The help text, or null.</param>
/// <param name="Type">The type, which decides the input.</param>
/// <param name="MaxLength">The maximum length of a text.</param>
/// <param name="IsUserEditable">Whether the User may change the value; otherwise it is only shown.</param>
/// <param name="Text">The value as text for the form, see <see cref="UserAttribute.FormatText(System.Text.Json.JsonElement?)"/>, or empty.</param>
public sealed record ProfileAttribute(
    string Name,
    string DisplayName,
    string? Description,
    UserAttributeType Type,
    int MaxLength,
    bool IsUserEditable,
    string Text);
