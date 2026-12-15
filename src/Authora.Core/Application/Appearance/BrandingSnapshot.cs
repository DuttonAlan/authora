// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.Security.Cryptography;
using System.Text;

using Authora.Core.Domain.Entities;
using Authora.Core.Domain.Enums;
using Authora.Core.Domain.ValueObjects;

namespace Authora.Core.Application.Appearance;

/// <summary>
///     An immutable copy of the Branding for rendering the pages, with its derived colors.
/// </summary>
/// <param name="ProductName">The product name.</param>
/// <param name="AccentColor">The accent color.</param>
/// <param name="NeutralTone">The greys.</param>
/// <param name="CornerStyle">The corners.</param>
/// <param name="ColorScheme">Light, dark or following the system.</param>
/// <param name="ShowSignInTarget">Whether the sign-in pages name the application the User signs in to.</param>
/// <param name="PrivacyUrl">The privacy policy linked at the bottom of every page, or null.</param>
/// <param name="TermsUrl">The terms of use linked at the bottom of every page, or null.</param>
/// <param name="SupportUrl">Where Users get help, linked at the bottom of every page, or null.</param>
/// <param name="Palette">The colors derived from the accent color and the greys.</param>
/// <param name="Logo">The logo, or null.</param>
/// <param name="LogoContentType">The media type of the logo, or null.</param>
/// <param name="Version">
///     A short hash of everything above. Added to the addresses of the stylesheet and the logo, so browsers may cache
///     them for good and still load a changed Branding at once.
/// </param>
public sealed record BrandingSnapshot(
    string ProductName,
    RgbColor AccentColor,
    NeutralTone NeutralTone,
    CornerStyle CornerStyle,
    ColorScheme ColorScheme,
    bool ShowSignInTarget,
    string? PrivacyUrl,
    string? TermsUrl,
    string? SupportUrl,
    BrandingPalette Palette,
    ReadOnlyMemory<byte>? Logo,
    string? LogoContentType,
    string Version)
{
    /// <summary>
    ///     Whether a logo is set.
    /// </summary>
    public bool HasLogo => Logo is not null;

    /// <summary>
    ///     Whether any link is shown at the bottom of the pages.
    /// </summary>
    public bool HasFooterLinks => PrivacyUrl is not null || TermsUrl is not null || SupportUrl is not null;

    /// <summary>
    ///     Copies a Branding.
    /// </summary>
    /// <param name="branding">The Branding.</param>
    /// <returns>The snapshot.</returns>
    public static BrandingSnapshot From(Branding branding)
    {
        ArgumentNullException.ThrowIfNull(branding);

        var accent = RgbColor.Parse(branding.AccentColor);

        return new BrandingSnapshot(
            branding.ProductName,
            accent,
            branding.NeutralTone,
            branding.CornerStyle,
            branding.ColorScheme,
            branding.ShowSignInTarget,
            branding.PrivacyUrl,
            branding.TermsUrl,
            branding.SupportUrl,
            BrandingPalette.Create(accent, branding.NeutralTone),
            Copy(branding.Logo),
            branding.LogoContentType,
            ComputeVersion(branding));
    }

    private static ReadOnlyMemory<byte>? Copy(byte[]? image)
    {
        // Typed explicitly: a null byte[] would otherwise become an empty, not a missing, ReadOnlyMemory.
        return image is null ? (ReadOnlyMemory<byte>?)null : image.ToArray();
    }

    private static string ComputeVersion(Branding branding)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes(string.Join(
            '\n',
            branding.ProductName,
            branding.AccentColor,
            branding.NeutralTone,
            branding.CornerStyle,
            branding.ColorScheme,
            branding.ShowSignInTarget,
            branding.PrivacyUrl,
            branding.TermsUrl,
            branding.SupportUrl,
            branding.LogoContentType)));

        if (branding.Logo is not null)
        {
            hash.AppendData(branding.Logo);
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset())[..16];
    }
}
