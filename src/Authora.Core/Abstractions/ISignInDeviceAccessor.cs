// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Domain.ValueObjects;

namespace Authora.Core.Abstractions;

/// <summary>
///     Reads and writes the token that identifies the browser of the current request, see
///     <see cref="Domain.Entities.KnownDevice"/>, and describes the browser for a new Session.
/// </summary>
public interface ISignInDeviceAccessor
{
    /// <summary>
    ///     The token the browser sent, or null. Chosen by the sender, so it must be looked up.
    /// </summary>
    public string? Token { get; }

    /// <summary>
    ///     The browser and operating system of the current request, parsed from its <c>User-Agent</c>, and its IP
    ///     address, recorded with a new Session so the User recognizes it. <see cref="SessionDevice.Unknown"/> outside
    ///     of a request.
    /// </summary>
    public SessionDevice Device { get; }

    /// <summary>
    ///     Makes the browser keep a token. Does nothing outside of a request.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <param name="lifetime">How long the browser keeps it.</param>
    public void Remember(string token, TimeSpan lifetime);
}
