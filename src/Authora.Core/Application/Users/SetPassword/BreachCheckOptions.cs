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
    ///     Smallest allowed <see cref="Timeout"/>.
    /// </summary>
    public static readonly TimeSpan MinTimeout = TimeSpan.FromSeconds(1);

    /// <summary>
    ///     Largest allowed <see cref="Timeout"/>. The User waits for the check, so it is short.
    /// </summary>
    public static readonly TimeSpan MaxTimeout = TimeSpan.FromSeconds(10);

    /// <summary>
    ///     Largest allowed <see cref="MinimumBreachCount"/>. A larger one would accept passwords that are in every list
    ///     attackers use, and so turn the check off without saying so.
    /// </summary>
    public const int MaxMinimumBreachCount = 1000;

    /// <summary>
    ///     Whether new passwords are checked. Defaults to <see langword="false"/>, so Authora sends nothing to another
    ///     service unless the operator decides so.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    ///     The URL of the range API, to which the first five characters of the hash are appended as a path segment.
    ///     HTTPS only. Defaults to the one of Have I Been Pwned; set it for a self-hosted mirror.
    /// </summary>
    public string Endpoint { get; set; } = "https://api.pwnedpasswords.com/range";

    /// <summary>
    ///     Whether the <see cref="Endpoint"/> may be at a loopback, private, link-local or other non-public address,
    ///     e.g. a mirror inside the own network. Defaults to <see langword="false"/>.
    /// </summary>
    public bool AllowPrivateNetworks { get; set; }

    /// <summary>
    ///     How long the check may take before the password is accepted without it. Defaults to 3 seconds, between
    ///     <see cref="MinTimeout"/> and <see cref="MaxTimeout"/>.
    /// </summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary>
    ///     How often a password must appear in breaches to be refused. Defaults to 1: every known password. At
    ///     most <see cref="MaxMinimumBreachCount"/>.
    /// </summary>
    public int MinimumBreachCount { get; set; } = 1;
}
