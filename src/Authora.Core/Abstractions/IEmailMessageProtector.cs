// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Application.Email;

namespace Authora.Core.Abstractions;

/// <summary>
///     Encrypts emails that wait for delivery. They contain one-time codes and links, which Authora otherwise stores only
///     as hashes, but sending an email needs its text.
/// </summary>
public interface IEmailMessageProtector
{
    /// <summary>
    ///     Encrypts an email.
    /// </summary>
    /// <param name="message">The email.</param>
    /// <returns>The encrypted email as text.</returns>
    public string Protect(EmailMessage message);

    /// <summary>
    ///     Decrypts an email.
    /// </summary>
    /// <param name="protectedMessage">The encrypted email.</param>
    /// <returns>The email, or null if it cannot be decrypted, e.g. because the key ring was lost.</returns>
    public EmailMessage? Unprotect(string protectedMessage);
}
