// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

namespace Authora.Core.Application.Email;

/// <summary>
///     The placeholders the texts of the emails can contain, written as <c>{{name}}</c>. Which ones have a
///     value depends on the email, see <see cref="EmailContents"/>.
/// </summary>
public static class EmailPlaceholders
{
    /// <summary>The first name of the recipient.</summary>
    public const string UserFirstName = "user.firstName";

    /// <summary>The last name of the recipient.</summary>
    public const string UserLastName = "user.lastName";

    /// <summary>The email address of the account, which is the recipient except for <c>email-changed</c>.</summary>
    public const string UserEmail = "user.email";

    /// <summary>The product name of the Branding.</summary>
    public const string ProductName = "productName";

    /// <summary>The address of Authora, its Issuer.</summary>
    public const string Issuer = "issuer";

    /// <summary>How long the link or code works, e.g. <c>30 minutes</c>.</summary>
    public const string ValidFor = "validFor";

    /// <summary>When the password or the email address was changed, e.g. <c>2026-11-20 14:05 UTC</c>.</summary>
    public const string ChangedAt = "changedAt";

    /// <summary>When the password was reset, e.g. <c>2026-11-20 14:05 UTC</c>.</summary>
    public const string ResetAt = "resetAt";

    /// <summary>When the account was deleted, e.g. <c>2026-11-20 14:05 UTC</c>.</summary>
    public const string DeletedAt = "deletedAt";

    /// <summary>The previous email address of the account.</summary>
    public const string OldEmail = "oldEmail";

    /// <summary>
    ///     The link to the "Forgot password?" page. Empty when the reset is not offered; a paragraph with it is then
    ///     left out.
    /// </summary>
    public const string PasswordResetLink = "passwordResetLink";
}
