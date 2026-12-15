// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Microsoft.Extensions.Logging;

namespace Authora.Infrastructure.Security;

/// <summary>
///     Log messages of the key handling and the check of new passwords. Key material is never logged, only the
///     <c>kid</c>, and nothing about a password, not even a part of its hash.
/// </summary>
internal static partial class SecurityLog
{
    [LoggerMessage(EventId = 9001, Level = LogLevel.Information, Message = "ID Tokens are signed with key {KeyId}. {PublishedKeys} key(s) are published in the JWKS.")]
    public static partial void SigningKeysLoaded(this ILogger logger, string keyId, int publishedKeys);

    [LoggerMessage(EventId = 9002, Level = LogLevel.Warning, Message = "The key files changed. ID Tokens are now signed with key {KeyId}. {PublishedKeys} key(s) are published in the JWKS.")]
    public static partial void SigningKeysReloaded(this ILogger logger, string keyId, int publishedKeys);

    [LoggerMessage(EventId = 9003, Level = LogLevel.Error, Message = "The changed key files could not be loaded. The previous keys stay in use until the files are fixed.")]
    public static partial void SigningKeysReloadFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 9004, Level = LogLevel.Warning, Message = "The signing key file {Path} can be read or written by other users of the system. Allow only the user that runs Authora, e.g. with 'chmod 600'.")]
    public static partial void SigningKeyFileReadableByOthers(this ILogger logger, string path);

    [LoggerMessage(EventId = 9005, Level = LogLevel.Warning, Message = "The change of the signing keys could not be recorded in the audit log. It is retried with the next check.")]
    public static partial void SigningKeysAuditFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 9006, Level = LogLevel.Warning, Message = "A new password could not be checked against known data breaches and was accepted without the check: {Reason}")]
    public static partial void PasswordBreachCheckFailed(this ILogger logger, string reason);

    [LoggerMessage(EventId = 9007, Level = LogLevel.Error, Message = "The check of new passwords against known data breaches does not work: the request to {Endpoint} at startup failed: {Reason}. New passwords are accepted without the check until it answers.")]
    public static partial void PasswordBreachCheckUnavailable(this ILogger logger, string endpoint, string reason);
}
