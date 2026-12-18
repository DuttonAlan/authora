// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.Security.Cryptography;
using System.Text.Json;

using Authora.Core.Abstractions;
using Authora.Core.Application.Email;

using Microsoft.AspNetCore.DataProtection;

namespace Authora.Api.Security;

/// <summary>
///     Encrypts the emails that wait for delivery with ASP.NET Core Data Protection, under a purpose of its own, so no
///     other protected value can be passed off as one.
/// </summary>
/// <param name="dataProtectionProvider">The Data Protection of Authora.</param>
public sealed class DataProtectionEmailMessageProtector(IDataProtectionProvider dataProtectionProvider) : IEmailMessageProtector
{
    /// <summary>
    ///     The purpose of the protector. Changing it makes every stored email unreadable.
    /// </summary>
    public const string Purpose = "Authora.Email.Outbox.v1";

    private readonly IDataProtector _protector = dataProtectionProvider.CreateProtector(Purpose);

    /// <inheritdoc/>
    public string Protect(EmailMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);

        return Convert.ToBase64String(_protector.Protect(JsonSerializer.SerializeToUtf8Bytes(message)));
    }

    /// <inheritdoc/>
    public EmailMessage? Unprotect(string protectedMessage)
    {
        ArgumentNullException.ThrowIfNull(protectedMessage);

        try
        {
            return JsonSerializer.Deserialize<EmailMessage>(_protector.Unprotect(Convert.FromBase64String(protectedMessage)));
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException or JsonException)
        {
            // The key is missing or revoked, or the value was changed.
            return null;
        }
    }
}
