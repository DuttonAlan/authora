// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

namespace Authora.Core.Domain.Enums;

/// <summary>
///     Defines what a User may do in Authora's own admin API and admin interface. A User without an admin role has no
///     access. Applications never see it; they use API Roles.
/// </summary>
public enum AdminRole
{
    /// <summary>
    ///     Reads everything, changes nothing.
    /// </summary>
    Viewer = 1,

    /// <summary>
    ///     Reads and changes everything, and gives Users their admin role.
    /// </summary>
    Administrator = 2
}
