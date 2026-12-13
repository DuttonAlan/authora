// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

namespace Authora.Core.Application.Account.SignOutSession;

/// <summary>
///     The outcome of signing out of another Session on the account page.
/// </summary>
public enum SignOutSessionResult
{
    /// <summary>
    ///     The Session ended, or had already ended.
    /// </summary>
    SignedOut,

    /// <summary>
    ///     The User has no Session with this Id. Other Users' Sessions count as not existing.
    /// </summary>
    NotFound,

    /// <summary>
    ///     It is the Session of the request. The User signs out of it at <c>/account/logout</c>.
    /// </summary>
    CurrentSession
}
