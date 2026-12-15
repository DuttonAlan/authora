// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Microsoft.Extensions.Logging;

namespace Authora.Infrastructure.Security;

/// <summary>
///     Log messages of the check of new passwords. Nothing about a password is ever logged, not even a part of its hash.
/// </summary>
internal static partial class SecurityLog
{
    [LoggerMessage(EventId = 9006, Level = LogLevel.Warning, Message = "A new password could not be checked against known data breaches and was accepted without the check: {Reason}")]
    public static partial void PasswordBreachCheckFailed(this ILogger logger, string reason);

    [LoggerMessage(EventId = 9007, Level = LogLevel.Error, Message = "The check of new passwords against known data breaches does not work: the request to {Endpoint} at startup failed: {Reason}. New passwords are accepted without the check until it answers.")]
    public static partial void PasswordBreachCheckUnavailable(this ILogger logger, string endpoint, string reason);
}
