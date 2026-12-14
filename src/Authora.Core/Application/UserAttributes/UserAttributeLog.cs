// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Microsoft.Extensions.Logging;

namespace Authora.Core.Application.UserAttributes;

/// <summary>
///     Log messages for changes to the definitions of custom User attributes.
/// </summary>
internal static partial class UserAttributeLog
{
    [LoggerMessage(EventId = 3101, Level = LogLevel.Information, Message = "User attribute {AttributeId} ({AttributeName}) was created.")]
    public static partial void UserAttributeCreated(this ILogger logger, Guid attributeId, string attributeName);

    [LoggerMessage(EventId = 3102, Level = LogLevel.Information, Message = "User attribute {AttributeId} ({AttributeName}) was updated.")]
    public static partial void UserAttributeUpdated(this ILogger logger, Guid attributeId, string attributeName);

    [LoggerMessage(EventId = 3103, Level = LogLevel.Warning, Message = "User attribute {AttributeId} ({AttributeName}) was deleted and its value removed from {UserCount} Users.")]
    public static partial void UserAttributeDeleted(this ILogger logger, Guid attributeId, string attributeName, int userCount);
}
