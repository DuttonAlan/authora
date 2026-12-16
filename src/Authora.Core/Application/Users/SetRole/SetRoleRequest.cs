// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.ComponentModel.DataAnnotations;

using Authora.Core.Domain.Enums;

namespace Authora.Core.Application.Users.SetRole;

/// <summary>
///     Represents the request to give a User an admin role.
/// </summary>
/// <param name="Role" example="Viewer">The admin role: <c>Viewer</c> or <c>Administrator</c>.</param>
public sealed record SetRoleRequest([Required, EnumDataType(typeof(AdminRole))] AdminRole? Role);
