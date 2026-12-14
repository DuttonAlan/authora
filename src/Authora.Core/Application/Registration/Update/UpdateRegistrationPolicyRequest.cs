// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.ComponentModel.DataAnnotations;

namespace Authora.Core.Application.Registration.Update;

/// <summary>
///     Represents the request to change whether people can create their own account and delete it again.
///     <c>enabled</c> and <c>requireApproval</c> are replaced, so both are required; <c>allowAccountDeletion</c> keeps
///     its value when it is left out.
/// </summary>
/// <param name="Enabled" example="true">Whether people can create their own account on the sign-in pages. Needs email delivery.</param>
/// <param name="RequireApproval" example="false">Whether a new account cannot sign in until an administrator approves it.</param>
/// <param name="AllowAccountDeletion" example="true">Whether signed-in Users can delete their own account. Left out: unchanged.</param>
public sealed record UpdateRegistrationPolicyRequest(
    [Required] bool? Enabled,
    [Required] bool? RequireApproval,
    bool? AllowAccountDeletion = null);
