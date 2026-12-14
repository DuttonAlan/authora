// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

namespace Authora.Core.Application.UserAttributes.Create;

/// <summary>
///     Represents the response for defining a custom User attribute.
/// </summary>
/// <param name="Id" example="0199d1a2-7c3e-7b4a-9f10-4c963f66afa6">Id of the created attribute.</param>
public sealed record CreateUserAttributeResponse(Guid Id);
