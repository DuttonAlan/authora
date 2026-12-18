// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.Globalization;
using System.Text.RegularExpressions;

using Authora.Core.Domain.Exceptions;

namespace Authora.Core.Domain.ValueObjects;

/// <summary>
///     A Redirect URI registered for a Client, to which the authorization result is sent.
///     Immutable and compared by value.
/// </summary>
/// <remarks>
///     Instances can only be created via <see cref="Create(string)"/>, so an invalid Redirect URI can never exist.
/// </remarks>
public sealed partial record RedirectUri
{
    /// <summary>
    ///     The Redirect URI exactly as it was registered.
    /// </summary>
    public string Value { get; }

    private RedirectUri(string value) => Value = value;

    /// <summary>
    ///     Creates a validated Redirect URI.
    /// </summary>
    /// <param name="value">The Redirect URI to register.</param>
    /// <returns>The created Redirect URI.</returns>
    /// <exception cref="DomainValidationException">
    ///     Thrown when the URI is not absolute, contains a fragment, user information or whitespaces, or does not use
    ///     HTTPS (HTTP is only allowed for the loopback IP literals <c>127.0.0.1</c> and <c>[::1]</c>).
    /// </exception>
    public static RedirectUri Create(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri))
        {
            throw new DomainValidationException("Redirect URI must be absolute.", nameof(value));
        }

        if (!string.IsNullOrEmpty(uri.Fragment))
        {
            throw new DomainValidationException("Redirect URI must not contain a fragment.", nameof(value));
        }

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            throw new DomainValidationException("Redirect URI must not contain user information.", nameof(value));
        }

        // RFC 8252, Section 8.3: loopback redirects must use an IP literal, because "localhost" depends on name
        // resolution and could be resolved to a remote host.
        var isLoopbackIp = uri.Scheme == Uri.UriSchemeHttp
            && uri.HostNameType is UriHostNameType.IPv4 or UriHostNameType.IPv6
            && uri.IsLoopback;

        if (uri.Scheme != Uri.UriSchemeHttps && !isLoopbackIp)
        {
            throw new DomainValidationException(
                "Redirect URI must use HTTPS (HTTP only for the loopback IP addresses 127.0.0.1 and [::1]).",
                nameof(value));
        }

        if (value != value.Trim())
        {
            throw new DomainValidationException("Redirect URI can't contain whitespaces.", nameof(value));
        }

        return new RedirectUri(value);
    }

    /// <summary>
    ///     Whether this is a loopback Redirect URI (<c>http://127.0.0.1</c> or <c>http://[::1]</c>), which
    ///     <see cref="MatchesWithAnyLoopbackPort"/> accepts with any port.
    /// </summary>
    public bool IsLoopback => LoopbackPattern().IsMatch(Value);

    /// <summary>
    ///     Checks whether the requested URI exactly matches this one (case-sensitive), as required by OAuth 2.1.
    /// </summary>
    /// <param name="requested">The requested URI.</param>
    /// <returns><see langword="true"/> if both URIs are identical, otherwise <see langword="false"/>.</returns>
    public bool Matches(string requested) => string.Equals(Value, requested, StringComparison.Ordinal);

    /// <summary>
    ///     Like <see cref="Matches"/>, but a loopback Redirect URI also matches with another port or none: a program that
    ///     receives the response on a free port of the User's machine only knows it when it starts (RFC 8252, Section 7.3).
    /// </summary>
    /// <remarks>
    ///     Compares the text and not a parsed URI, whose normalization could make different URIs equal. Between the IP
    ///     address and the registered rest, only a port is accepted, so no other host or user information fits.
    /// </remarks>
    /// <param name="requested">The <c>redirect_uri</c> from the authorization request.</param>
    /// <returns><see langword="true"/> if both URIs are identical, apart from the port of a loopback URI.</returns>
    public bool MatchesWithAnyLoopbackPort(string requested)
    {
        ArgumentNullException.ThrowIfNull(requested);

        if (Matches(requested))
        {
            return true;
        }

        var registered = LoopbackPattern().Match(Value);
        var actual = LoopbackPattern().Match(requested);

        return registered.Success
            && actual.Success
            && string.Equals(registered.Groups["host"].Value, actual.Groups["host"].Value, StringComparison.Ordinal)
            && string.Equals(registered.Groups["rest"].Value, actual.Groups["rest"].Value, StringComparison.Ordinal)
            && (!actual.Groups["port"].Success
                || (ushort.TryParse(actual.Groups["port"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var port) && port > 0));
    }

    // The IP literals as they are written in RFC 8252. Other spellings, e.g. 127.1 or [0::1], only match exactly.
    [GeneratedRegex(@"\Ahttp://(?<host>127\.0\.0\.1|\[::1\])(?::(?<port>[0-9]{1,5}))?(?<rest>(?:[/?].*)?)\z", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex LoopbackPattern();
}
