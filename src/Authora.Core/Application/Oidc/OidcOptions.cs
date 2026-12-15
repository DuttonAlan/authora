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
    ///     Removed: the path of a PEM file with the signing key. Authora generates its signing keys itself, see
    ///     <see cref="AutomaticKeys"/>. Only read to stop the start with an explanation while it is still set, because
    ///     ignoring it would silently stop publishing the key that signed the tokens still in use.
    /// </summary>
    public string SigningKeyPath { get; set; } = string.Empty;

    /// <summary>
    ///     Paths of PEM files with further RSA keys (at least 2048 bits) that are published in the JWKS but never sign,
    ///     e.g. the key file of an earlier version until the tokens it signed have expired. Relative paths are resolved
    ///     against the content root. Public keys are enough, of private keys only the public part is published.
    /// </summary>
    public List<string> AdditionalKeyPaths { get; set; } = [];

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
    ///     How often every instance maintains the signing keys and reads them and the files of
    ///     <see cref="AdditionalKeyPaths"/> again. Defaults to 1 minute, between <see cref="MinKeyReloadInterval"/> and
    ///     <see cref="MaxKeyReloadInterval"/>. Changing the interval itself needs a restart.
    /// </summary>
    public TimeSpan KeyReloadInterval { get; set; } = TimeSpan.FromMinutes(1);
}
