// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Api.Authorization;
using Authora.Core.Application.Authorization;
using Authora.Core.Application.UserAttributes;
using Authora.Core.Application.UserAttributes.Create;
using Authora.Core.Application.UserAttributes.Delete;
using Authora.Core.Application.UserAttributes.Get;
using Authora.Core.Application.UserAttributes.GetAll;
using Authora.Core.Application.UserAttributes.Update;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Authora.Api.Controllers;

/// <summary>
///     Provides the Endpoints to define custom User attributes, which Scopes release to applications as claims.
/// </summary>
/// <remarks>
///     The values are set per User with <c>PUT /api/users/{id}</c>, or by the Users themselves on their account page
///     for attributes they may edit. Which Scopes release an attribute is set on the Scope with <c>PUT /api/scopes/{id}</c>.
/// </remarks>
/// <param name="createUserAttributeService">The Service to create an attribute.</param>
/// <param name="deleteUserAttributeService">The Service to delete an attribute.</param>
/// <param name="getAllUserAttributesService">The Service to get all attributes.</param>
/// <param name="getUserAttributeService">The Service to get an attribute.</param>
/// <param name="updateUserAttributeService">The Service to change an attribute.</param>
[ApiController]
[Authorize(AuthorizationPolicies.AdminApi)]
[Route("api/user-attributes")]
[Tags("User attributes")]
public sealed class UserAttributesController(
    CreateUserAttributeService createUserAttributeService,
    DeleteUserAttributeService deleteUserAttributeService,
    GetAllUserAttributesService getAllUserAttributesService,
    GetUserAttributeService getUserAttributeService,
    UpdateUserAttributeService updateUserAttributeService) : ControllerBase
{
    /// <summary>
    ///     Defines a custom User attribute.
    /// </summary>
    /// <remarks>
    ///     Leading and trailing whitespace is trimmed from the Display Name and Description.
    ///     Name and type cannot be changed after creation, because applications read the claim.
    ///     The Name must not be a claim of OpenID Connect, OAuth or Authora, e.g. <c>sub</c>, <c>email</c>,
    ///     <c>phone_number</c>, <c>roles</c> or <c>groups</c> (compared case-insensitively).
    /// </remarks>
    /// <param name="request">The request to create the attribute.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>201 Created with the Id of the created attribute.</returns>
    /// <response code="201">Responds with the Id of the created attribute and its location in the Location header.</response>
    /// <response code="400">Responds with validation problem details if the request body is invalid, the Name is reserved, or the Pattern is not a valid regular expression.</response>
    /// <response code="409">Responds with problem details if the Name is already used by another attribute.</response>
    /// <response code="500">Responds with problem details if an unexpected error occurred.</response>
    [HttpPost]
    [Consumes("application/json")]
    [ProducesResponseType<CreateUserAttributeResponse>(StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
    [Authorize(PermissionNames.UserAttributes.Manage)]
    public async Task<IActionResult> Create(
        CreateUserAttributeRequest request,
        CancellationToken cancellationToken)
    {
        var id = await createUserAttributeService.ExecuteAsync(request, cancellationToken);

        return CreatedAtAction(nameof(Get), new { id }, new CreateUserAttributeResponse(id));
    }

    /// <summary>
    ///     Deletes the custom User attribute based on the given Id.
    /// </summary>
    /// <remarks>
    ///     Also removes its value from every User and its release by Scopes, so applications stop getting the claim.
    ///     JWT Access Tokens already issued keep it until they expire.
    ///     This operation is idempotent: deleting an attribute that does not exist also succeeds.
    /// </remarks>
    /// <param name="id" example="0199d1a2-7c3e-7b4a-9f10-4c963f66afa6">Id of the attribute.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>204 No Content.</returns>
    /// <response code="204">Responds with no content once the attribute was deleted, or if no attribute with the given Id exists.</response>
    /// <response code="500">Responds with problem details if an unexpected error occurred.</response>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
    [Authorize(PermissionNames.UserAttributes.Manage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        await deleteUserAttributeService.ExecuteAsync(id, cancellationToken);

        return NoContent();
    }

    /// <summary>
    ///     Gets all custom User attributes, ordered by their Name.
    /// </summary>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>200 OK with all attributes.</returns>
    /// <response code="200">Responds with all attributes, or an empty list if none is defined.</response>
    /// <response code="500">Responds with problem details if an unexpected error occurred.</response>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<UserAttributeResponse>>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
    [Authorize(PermissionNames.UserAttributes.Read)]
    public async Task<IActionResult> GetAll(CancellationToken cancellationToken)
    {
        return Ok(await getAllUserAttributesService.ExecuteAsync(cancellationToken));
    }

    /// <summary>
    ///     Gets the custom User attribute based on the given Id.
    /// </summary>
    /// <param name="id" example="0199d1a2-7c3e-7b4a-9f10-4c963f66afa6">Id of the attribute.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>200 OK with the attribute, or 404 Not Found if it does not exist.</returns>
    /// <response code="200">Responds with the attribute matching the given Id.</response>
    /// <response code="404">Responds with problem details if no attribute with the given Id exists.</response>
    /// <response code="500">Responds with problem details if an unexpected error occurred.</response>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<UserAttributeResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
    [Authorize(PermissionNames.UserAttributes.Read)]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken)
    {
        var attribute = await getUserAttributeService.ExecuteAsync(id, cancellationToken);

        return attribute is null ? NotFound() : Ok(attribute);
    }

    /// <summary>
    ///     Changes the custom User attribute based on the given Id.
    /// </summary>
    /// <remarks>
    ///     This is a partial update: only fields that are set in the request are changed, fields that are null or
    ///     missing are left unchanged. An empty Description or Pattern removes it, a maximum length of 0 removes it.
    ///     Name and type cannot be changed. New rules apply to values set afterwards; stored values stay.
    ///     Values that Users entered also stay when they may no longer change the attribute, and applications cannot tell
    ///     them from those an administrator set. Send ClearValues to remove the value from every User.
    /// </remarks>
    /// <param name="id" example="0199d1a2-7c3e-7b4a-9f10-4c963f66afa6">Id of the attribute.</param>
    /// <param name="request">The request to change the attribute.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>204 No Content if the attribute was changed.</returns>
    /// <response code="204">Responds with no content once the attribute was changed.</response>
    /// <response code="400">Responds with validation problem details if the request body is invalid, a Pattern or maximum length is set for a type without texts, or ClearValues is set while Users may change the attribute.</response>
    /// <response code="404">Responds with problem details if no attribute with the given Id exists.</response>
    /// <response code="500">Responds with problem details if an unexpected error occurred.</response>
    [HttpPut("{id:guid}")]
    [Consumes("application/json")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
    [Authorize(PermissionNames.UserAttributes.Manage)]
    public async Task<IActionResult> Update(
        Guid id,
        UpdateUserAttributeRequest request,
        CancellationToken cancellationToken)
    {
        await updateUserAttributeService.ExecuteAsync(id, request, cancellationToken);

        return NoContent();
    }
}
