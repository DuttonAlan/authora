// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Domain.Enums;

namespace Authora.Core.Application.Users.GetCurrent;

/// <summary>
///     The User of the Access Token and what the User may do in the admin API.
/// </summary>
/// <param name="Id" example="3fa85f64-5717-4562-b3fc-2c963f66afa6">Id of the User.</param>
/// <param name="Email" example="admin@example.com">Email of the User.</param>
/// <param name="FirstName" example="Ada">First Name of the User.</param>
/// <param name="LastName" example="Lovelace">Last Name of the User.</param>
/// <param name="Role" example="Administrator">The admin role of the User, <c>Viewer</c> or <c>Administrator</c>, or null if the User has no access.</param>
/// <param name="EmailEnabled" example="true">Whether email delivery is configured, so Users can be invited by email.</param>
/// <param name="PasswordEnabled" example="true">Whether Users sign in with a password, so the admin interface can offer to set one.</param>
public sealed record GetCurrentUserResponse(
    Guid Id,
    string Email,
    string FirstName,
    string LastName,
    AdminRole? Role,
    bool EmailEnabled,
    bool PasswordEnabled);
