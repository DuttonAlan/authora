// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.ComponentModel.DataAnnotations;

using Authora.Api.Authentication;
using Authora.Api.Authorization;
using Authora.Core.Abstractions;
using Authora.Core.Application.Account.DeleteAccount;
using Authora.Core.Application.Exceptions;
using DomainUser = Authora.Core.Domain.Entities.User;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Authora.Api.Pages.Account;

/// <summary>
///     The page where a signed-in User deletes their own account, after typing their Email to confirm.
/// </summary>
/// <remarks>
///     Requires a recent authentication, and a second factor in the Session if the User has one: a Session without it
///     first completes a step-up. Not found while the registration policy does not let Users delete their account.
///     Afterwards the User is signed out everywhere, and the page says so.
/// </remarks>
/// <param name="deleteAccountService">The Service to check and delete the account.</param>
/// <param name="emailSender">Tells whether a confirmation was sent by email.</param>
[Authorize(Policy = AuthorizationPolicies.RecentAuthentication)]
public sealed class DeleteAccountModel(DeleteAccountService deleteAccountService, IEmailSender emailSender) : PageModel
{
    /// <summary>
    ///     Path of the page.
    /// </summary>
    public const string PagePath = "/account/delete";

    /// <summary>
    ///     The message when the confirmation is not the Email of the User.
    /// </summary>
    public const string WrongConfirmationMessage = "Type your email address exactly as shown to confirm.";

    /// <summary>
    ///     The message when the User is the last administrator.
    /// </summary>
    public const string LastAdministratorMessage = "You are the only administrator, so you cannot delete your account. Make someone else an administrator first.";

    /// <summary>
    ///     The message when the User was changed at the same time, e.g. in another tab.
    /// </summary>
    public const string ConflictMessage = "Your account was changed at the same time. Please try again.";

    /// <summary>
    ///     What the User types to confirm: their Email.
    /// </summary>
    [BindProperty]
    [Required(ErrorMessage = WrongConfirmationMessage)]
    [StringLength(DomainUser.EmailMaxLength, ErrorMessage = WrongConfirmationMessage)]
    public string Confirmation { get; set; } = string.Empty;

    /// <summary>
    ///     Whether the account has just been deleted.
    /// </summary>
    public bool Deleted { get; private set; }

    /// <summary>
    ///     Whether the User must complete their second factor in this Session first.
    /// </summary>
    public bool NeedsStepUp { get; private set; }

    /// <summary>
    ///     Whether the User is the last administrator and cannot delete their account.
    /// </summary>
    public bool IsLastAdministrator { get; private set; }

    /// <summary>
    ///     The error to show, or null.
    /// </summary>
    public string? ErrorMessage { get; private set; }

    /// <summary>
    ///     The Email of the signed-in User, which they type to confirm.
    /// </summary>
    public string? SignedInEmail => User.FindFirst(SessionClaimTypes.Email)?.Value;

    /// <summary>
    ///     Whether Authora sends emails, and so a confirmation of the deletion.
    /// </summary>
    public bool SendsEmail => emailSender.IsEnabled;

    /// <summary>
    ///     The step-up that comes back to this page.
    /// </summary>
    public string StepUpUrl => $"{StepUpModel.PagePath}?returnUrl={Uri.EscapeDataString(PagePath)}";

    /// <summary>
    ///     Shows the form, or what the User must do first.
    /// </summary>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>The page, or a redirect to sign in again.</returns>
    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        var status = await deleteAccountService.CheckAsync(User.GetUserId(), User.GetSessionId(), cancellationToken);

        return Show(status);
    }

    /// <summary>
    ///     Checks the confirmation and deletes the account.
    /// </summary>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>The page with a confirmation or an error, or a redirect to sign in again.</returns>
    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();
        var sessionId = User.GetSessionId();

        DeleteAccountResult result;

        try
        {
            result = await deleteAccountService.ExecuteAsync(userId, sessionId, ModelState.IsValid ? Confirmation : null, cancellationToken);
        }
        catch (ConflictException)
        {
            // The last administrator, or a change at the same time.
            if (await deleteAccountService.CheckAsync(userId, sessionId, cancellationToken) == DeleteAccountResult.LastAdministrator)
            {
                IsLastAdministrator = true;
                Response.StatusCode = StatusCodes.Status409Conflict;

                return Page();
            }

            return Failed(ConflictMessage);
        }

        switch (result)
        {
            case DeleteAccountResult.Deleted:
                // The Session was revoked with the account; the browser forgets it too.
                SessionCookie.Delete(Response);
                Deleted = true;

                return Page();

            case DeleteAccountResult.WrongConfirmation:
                return Failed(WrongConfirmationMessage);

            default:
                return Show(result);
        }
    }

    private IActionResult Show(DeleteAccountResult status)
    {
        switch (status)
        {
            case DeleteAccountResult.Available:
                return Page();

            case DeleteAccountResult.StepUpRequired:
                NeedsStepUp = true;

                return Page();

            case DeleteAccountResult.LastAdministrator:
                IsLastAdministrator = true;

                return Page();

            case DeleteAccountResult.Disabled:
                return NotFound();

            case DeleteAccountResult.SignInRequired:
                // Sign in again, then come back here.
                return Forbid();

            default:
                SessionCookie.Delete(Response);

                return Redirect($"{Request.PathBase}{SessionAuthenticationHandler.SignInPath}?returnUrl={Uri.EscapeDataString($"{Request.PathBase}{PagePath}")}");
        }
    }

    private PageResult Failed(string message)
    {
        // The input helpers prefer the posted values, so they are removed from the ModelState as well.
        Confirmation = string.Empty;
        ModelState.Clear();
        ErrorMessage = message;

        return Page();
    }
}
