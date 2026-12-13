// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

namespace Authora.Core.Domain.ValueObjects;

/// <summary>
///     Where a Session was started: a coarse description of the browser and its operating system, parsed from the
///     <c>User-Agent</c> header, and the IP address of the sign-in. Only shown to the User and to administrators, so
///     they recognize their devices; never used for a security decision, because the browser chooses all of it.
/// </summary>
/// <param name="Browser">The browser, e.g. <c>Firefox</c>, or null if it is not known.</param>
/// <param name="OperatingSystem">The operating system, e.g. <c>Windows</c>, or null if it is not known.</param>
/// <param name="IpAddress">The IP address of the sign-in request, or null.</param>
public sealed record SessionDevice(string? Browser, string? OperatingSystem, string? IpAddress)
{
    /// <summary>
    ///     Maximum length of <see cref="Browser"/>.
    /// </summary>
    public const int BrowserMaxLength = 50;

    /// <summary>
    ///     Maximum length of <see cref="OperatingSystem"/>.
    /// </summary>
    public const int OperatingSystemMaxLength = 50;

    /// <summary>
    ///     Maximum length of <see cref="IpAddress"/> (the longest textual IPv6 address).
    /// </summary>
    public const int IpAddressMaxLength = 45;

    /// <summary>
    ///     Maximum length of a product name taken over from an unknown <c>User-Agent</c>, e.g. <c>curl</c>.
    /// </summary>
    private const int ProductMaxLength = 30;

    /// <summary>
    ///     Nothing is known about the device, e.g. for Sessions from before devices were recorded.
    /// </summary>
    public static readonly SessionDevice Unknown = new(Browser: null, OperatingSystem: null, IpAddress: null);

    // Checked in this order: most browsers also name the engines of others, e.g. Edge and Opera say "Chrome", Chrome
    // says "Safari", and browsers on iOS name their own token next to "Safari".
    private static readonly (string Token, string Name)[] Browsers =
    [
        ("Edg/", "Edge"),
        ("EdgiOS/", "Edge"),
        ("EdgA/", "Edge"),
        ("OPR/", "Opera"),
        ("OPiOS/", "Opera"),
        ("Vivaldi/", "Vivaldi"),
        ("SamsungBrowser/", "Samsung Internet"),
        ("YaBrowser/", "Yandex Browser"),
        ("Firefox/", "Firefox"),
        ("FxiOS/", "Firefox"),
        ("CriOS/", "Chrome"),
        ("Chromium/", "Chromium"),
        ("Chrome/", "Chrome"),
        ("Safari/", "Safari")
    ];

    // iOS before macOS (an iPhone says "like Mac OS X"), Android and ChromeOS before Linux.
    private static readonly (string Token, string Name)[] OperatingSystems =
    [
        ("Windows", "Windows"),
        ("iPhone", "iOS"),
        ("iPod", "iOS"),
        ("iPad", "iPadOS"),
        ("Android", "Android"),
        ("CrOS", "ChromeOS"),
        ("Macintosh", "macOS"),
        ("Mac OS X", "macOS"),
        ("Linux", "Linux"),
        ("FreeBSD", "FreeBSD")
    ];

    /// <summary>
    ///     Describes the device of a request.
    /// </summary>
    /// <param name="userAgent">The <c>User-Agent</c> header, or null.</param>
    /// <param name="ipAddress">The IP address of the request, or null.</param>
    /// <returns>The device; the parts that cannot be recognized are null.</returns>
    public static SessionDevice FromRequest(string? userAgent, string? ipAddress)
    {
        return new SessionDevice(
            ParseBrowser(userAgent),
            Find(userAgent, OperatingSystems),
            Truncate(string.IsNullOrWhiteSpace(ipAddress) ? null : ipAddress.Trim(), IpAddressMaxLength));
    }

    /// <summary>
    ///     Returns the value cut off at the given length.
    /// </summary>
    /// <param name="value">The value, or null.</param>
    /// <param name="maxLength">The maximum length.</param>
    /// <returns>The value, at most <paramref name="maxLength"/> characters long, or null.</returns>
    internal static string? Truncate(string? value, int maxLength)
    {
        return value is null || value.Length <= maxLength ? value : value[..maxLength];
    }

    private static string? ParseBrowser(string? userAgent)
    {
        if (string.IsNullOrWhiteSpace(userAgent))
        {
            return null;
        }

        // A Safari without "Version/" is a web view or another app, which cannot be named.
        var browser = Find(userAgent, Browsers);

        if (browser == "Safari" && !userAgent.Contains("Version/", StringComparison.Ordinal))
        {
            browser = null;
        }

        return browser ?? Product(userAgent);
    }

    private static string? Find(string? userAgent, (string Token, string Name)[] candidates)
    {
        if (string.IsNullOrEmpty(userAgent))
        {
            return null;
        }

        foreach (var (token, name) in candidates)
        {
            if (userAgent.Contains(token, StringComparison.Ordinal))
            {
                return name;
            }
        }

        return null;
    }

    // The first product of an unknown User-Agent, e.g. "curl" of "curl/8.5.0": only letters, digits and a few
    // separators, so nothing the browser sends ends up on the page except a short name.
    private static string? Product(string userAgent)
    {
        var product = userAgent.Trim().Split('/', ' ', ';', '(')[0];

        if (product.Length == 0
            || string.Equals(product, "Mozilla", StringComparison.OrdinalIgnoreCase)
            || !product.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.'))
        {
            return null;
        }

        return Truncate(product, ProductMaxLength);
    }
}
