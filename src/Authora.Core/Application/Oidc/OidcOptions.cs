// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

namespace Authora.Core.Application.Oidc;

/// <summary>
///     Settings of OpenID Connect, bound from the section <see cref="SectionName"/>.
/// </summary>
public sealed class OidcOptions
{
    /// <summary>
    ///     The configuration section of the settings.
    /// </summary>
    public const string SectionName = "Authora:Oidc";

    /// <summary>
    ///     Longest allowed <see cref="IdTokenLifetime"/>.
    /// </summary>
    public static readonly TimeSpan MaxIdTokenLifetime = TimeSpan.FromHours(1);

    /// <summary>
    ///     The schedule and size of the signing keys. They are stored in the database, encrypted with Data Protection.
    /// </summary>
    public AutomaticKeysOptions AutomaticKeys { get; set; } = new();

    /// <summary>
    ///     Lifetime of ID Tokens. Defaults to 5 minutes, at most <see cref="MaxIdTokenLifetime"/>. An ID Token is only
    ///     meant to be validated right after sign-in, not kept as a session.
    /// </summary>
    public TimeSpan IdTokenLifetime { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    ///     Smallest allowed <see cref="KeyReloadInterval"/>.
    /// </summary>
    public static readonly TimeSpan MinKeyReloadInterval = TimeSpan.FromSeconds(10);

    /// <summary>
    ///     Largest allowed <see cref="KeyReloadInterval"/>.
    /// </summary>
    public static readonly TimeSpan MaxKeyReloadInterval = TimeSpan.FromHours(1);

    /// <summary>
    ///     How often every instance maintains the signing keys and reads them again. Defaults to 1 minute, between
    ///     <see cref="MinKeyReloadInterval"/> and <see cref="MaxKeyReloadInterval"/>. Changing the interval itself needs
    ///     a restart.
    /// </summary>
    public TimeSpan KeyReloadInterval { get; set; } = TimeSpan.FromMinutes(1);
}
