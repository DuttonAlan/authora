// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

namespace Authora.Core.Application.Account;

/// <summary>
///     Settings of the password reset by email, bound from the section <see cref="SectionName"/>.
/// </summary>
/// <remarks>
///     Password reset needs email delivery (<c>Authora:Email:Host</c>). Without it, the sign-in page offers no reset and
///     administrators cannot send reset links.
/// </remarks>
public sealed class PasswordResetOptions
{
    /// <summary>
    ///     The configuration section of the settings.
    /// </summary>
    public const string SectionName = "Authora:PasswordReset";

    /// <summary>
    ///     How long a reset link works.
    /// </summary>
    public static readonly TimeSpan LinkLifetime = TimeSpan.FromMinutes(30);

    /// <summary>
    ///     How many reset links the sign-in page sends to one address per hour, against flooding a mailbox. Further
    ///     requests get the same answer but send nothing.
    /// </summary>
    public const int MaxEmailsPerHour = 3;

    /// <summary>
    ///     Whether Users can ask for a reset link on the sign-in page ("Forgot password?"). Defaults to
    ///     <see langword="true"/>. Links sent by an administrator work either way.
    /// </summary>
    public bool SelfServiceEnabled { get; set; } = true;
}
