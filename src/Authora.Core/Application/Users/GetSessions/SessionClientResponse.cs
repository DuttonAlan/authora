// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

namespace Authora.Core.Application.Users.GetSessions;

/// <summary>
///     A Client that received tokens in a Session.
/// </summary>
/// <param name="ClientId">Id of the Client.</param>
/// <param name="ClientName">Name of the Client.</param>
public sealed record SessionClientResponse(Guid ClientId, string ClientName);
