// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Abstractions;
using Authora.Core.Domain.Exceptions;

namespace Authora.Core.Application.Users.SetPassword;

/// <summary>
///     Refuses new passwords that are known from a data breach. Runs after the <see cref="PasswordPolicy"/>, which needs
///     no request to another service.
/// </summary>
/// <remarks>
///     The check can take as long as <see cref="BreachCheckOptions.Timeout"/>. Call it before a transaction or lock is
///     taken, and only once the caller proved that they may set the password, so strangers cannot cause requests.
/// </remarks>
/// <param name="breachedPasswordChecker">Looks the password up.</param>
public sealed class BreachedPasswordGuard(IBreachedPasswordChecker breachedPasswordChecker)
{
    /// <summary>
    ///     The message for a refused password. Also the key of its translations.
    /// </summary>
    public const string BreachedMessage =
        "This password is known from a data breach, so attackers will try it. Choose another one, e.g. a few unrelated words.";

    /// <summary>
    ///     Throws when a password is known from a data breach.
    /// </summary>
    /// <param name="password">The new password, which follows the <see cref="PasswordPolicy"/>.</param>
    /// <param name="paramName">The name of the parameter.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>A Task that completes once the password is checked.</returns>
    /// <exception cref="DomainValidationException">Thrown when the password is known from a data breach.</exception>
    public async Task ThrowIfBreachedAsync(string password, string paramName, CancellationToken cancellationToken = default)
    {
        if (await breachedPasswordChecker.IsBreachedAsync(password, cancellationToken))
        {
            throw new DomainValidationException(BreachedMessage, paramName);
        }
    }
}
