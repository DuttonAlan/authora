// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Microsoft.Extensions.Logging;

namespace Authora.Core.Application.Account.Sessions;

/// <summary>
///     Log messages of ending Sessions explicitly.
/// </summary>
internal static partial class SessionLog
{
    [LoggerMessage(EventId = 18001, Level = LogLevel.Information, Message = "Revoked {Sessions} Sessions of User {UserId} and {Grants} Grants approved in them.")]
    public static partial void SessionsEnded(this ILogger logger, Guid userId, int sessions, int grants);
}
