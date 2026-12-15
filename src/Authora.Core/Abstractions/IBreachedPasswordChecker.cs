// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

namespace Authora.Core.Abstractions;

/// <summary>
///     Looks up whether a password is part of a known data breach.
/// </summary>
public interface IBreachedPasswordChecker
{
    /// <summary>
    ///     Checks a password. The password and its full hash never leave Authora.
    /// </summary>
    /// <param name="password">The password.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>
    ///     <see langword="true"/> if the password is known from a breach; <see langword="false"/> if it is not, if the
    ///     check is turned off, or if the service could not answer (fail open).
    /// </returns>
    public Task<bool> IsBreachedAsync(string password, CancellationToken cancellationToken = default);
}
