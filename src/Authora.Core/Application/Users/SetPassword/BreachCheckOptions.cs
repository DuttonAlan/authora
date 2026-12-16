// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

namespace Authora.Core.Application.Users.SetPassword;

/// <summary>
///     Settings of the check of new passwords against known data breaches, bound from the section
///     <see cref="SectionName"/>.
/// </summary>
public sealed class BreachCheckOptions
{
    /// <summary>
    ///     The configuration section of the settings.
    /// </summary>
    public const string SectionName = "Authora:Passwords:BreachCheck";

    /// <summary>
    ///     The URL of the range API of Have I Been Pwned, to which the first five characters of the hash are appended as
    ///     a path segment.
    /// </summary>
    public const string Endpoint = "https://api.pwnedpasswords.com/range";

    /// <summary>
    ///     How long the check may take before the password is accepted without it. Short, because the User waits for it.
    /// </summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(3);

    /// <summary>
    ///     Whether new passwords are checked. Defaults to <see langword="false"/>, so Authora sends nothing to another
    ///     service unless the operator decides so.
    /// </summary>
    public bool Enabled { get; set; }
}
