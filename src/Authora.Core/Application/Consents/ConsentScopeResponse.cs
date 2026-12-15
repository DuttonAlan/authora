// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

namespace Authora.Core.Application.Consents;

/// <summary>
///     Represents a Scope of a Consent.
/// </summary>
/// <param name="Id" example="0199d1a2-7c3e-7b4a-9f10-4c963f66afa6">Id of the Scope.</param>
/// <param name="Name" example="orders.read">Name of the Scope as used in the scope parameter.</param>
/// <param name="DisplayName" example="Read your orders">Display Name of the Scope, as shown on the consent screen.</param>
public sealed record ConsentScopeResponse(Guid Id, string Name, string DisplayName);

/// <summary>
///     Represents a custom User attribute of a Consent.
/// </summary>
/// <param name="Id" example="0199d1a2-7c3e-7b4a-9f10-5c963f66afa6">Id of the attribute.</param>
/// <param name="Name" example="department">Name of the attribute, which is also the name of its claim.</param>
/// <param name="DisplayName" example="Department">Display Name of the attribute, as shown on the consent screen.</param>
public sealed record ConsentAttributeResponse(Guid Id, string Name, string DisplayName);
