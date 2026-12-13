// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Api.Authentication;
using Authora.Core.Application.Account.Security;
using Authora.Core.Application.Account.SignInMethods;
using Authora.Core.Application.Account.SignOutOtherSessions;
using Authora.Core.Application.Account.SignOutSession;
using Authora.Core.Application.ExternalSignIn.GetIdentities;
using Authora.Core.Application.Mfa.GetStatus;
using Authora.Core.Application.Users.GetSessions;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Authora.Api.Pages.Account;

/// <summary>
///     The security overview of a signed-in User: the devices they are signed in on, and links to change the password,
///     the connected applications, the linked accounts and the second factors. The name and Email are on
///     <see cref="AccountModel"/>. Users who are not signed in are sent to the sign-in page first.
/// </summary>
/// <remarks>
///     The User signs out of another device with <see cref="OnPostSignOutAsync"/>, or out of all other devices with
///     <see cref="OnPostSignOutOthersAsync"/>. The Session of the request stays; the User signs out of it at
///     <c>/account/logout</c>.
/// </remarks>
/// <param name="getAccountSecurityService">The Service to list the second factors of the User.</param>
/// <param name="getMfaStatusService">The Service to get the authenticator app, the recovery codes and the passkeys of the User.</param>
/// <param name="getExternalIdentitiesService">The Service to list the linked accounts at identity providers.</param>
/// <param name="getSignInMethodsService">The Service to tell whether the User has a password.</param>
/// <param name="getUserSessionsService">The Service to list the active Sessions of the User.</param>
/// <param name="signOutSessionService">The Service to end another Session of the User.</param>
/// <param name="signOutOtherSessionsService">The Service to end all other Sessions of the User.</param>
[Authorize]
public sealed class SecurityModel(
    GetAccountSecurityService getAccountSecurityService,
    GetMfaStatusService getMfaStatusService,
    GetExternalIdentitiesService getExternalIdentitiesService,
    GetSignInMethodsService getSignInMethodsService,
    GetUserSessionsService getUserSessionsService,
    SignOutSessionService signOutSessionService,
    SignOutOtherSessionsService signOutOtherSessionsService) : PageModel
{
    /// <summary>
    ///     Path of the page.
    /// </summary>
    public const string PagePath = "/account/security";

    /// <summary>
    ///     Query parameter after signing out of another device, so reloading the page does not send the form again.
    /// </summary>
    public const string SignedOutParameter = "signed-out";

    /// <summary>
    ///     Query parameter after signing out of all other devices.
    /// </summary>
    public const string SignedOutOthersParameter = "signed-out-others";

    /// <summary>
    ///     Shown after signing out of another device.
    /// </summary>
    public const string SignedOutMessage = "The device was signed out. Applications you used on it must sign you in again.";

    /// <summary>
    ///     Shown after signing out of all other devices.
    /// </summary>
    public const string SignedOutOthersMessage = "All other devices were signed out. This device stays signed in.";

    /// <summary>
    ///     The Email of the signed-in User.
    /// </summary>
    public string? SignedInEmail => User.FindFirst(SessionClaimTypes.Email)?.Value;

    /// <summary>
    ///     The active Sessions of the User, the current one first.
    /// </summary>
    public IReadOnlyList<UserSessionResponse> Sessions { get; private set; } = [];

    /// <summary>
    ///     Id of the Session of the request.
    /// </summary>
    public Guid CurrentSessionId => User.GetSessionId();

    /// <summary>
    ///     A confirmation to show, or null.
    /// </summary>
    public string? StatusMessage { get; private set; }

    /// <summary>
    ///     The second factors Authora offers and whether the User enrolled in them; empty if it offers none.
    /// </summary>
    public IReadOnlyList<SecondFactorStatusResponse> SecondFactors { get; private set; } = [];

    /// <summary>
    ///     The authenticator app, the recovery codes and the passkeys of the User.
    /// </summary>
    public MfaStatusResponse Mfa { get; private set; } = new(false, null, null, []);

    /// <summary>
    ///     The linked accounts at identity providers and the providers the User can still link.
    /// </summary>
    public ExternalIdentitiesResponse ExternalAccounts { get; private set; } = new([], []);

    /// <summary>
    ///     How the User can sign in, so the page offers to set a password if the User has none.
    /// </summary>
    public SignInMethodsResponse SignInMethods { get; private set; } = new(true, 0);

    /// <summary>
    ///     Shows the overview.
    /// </summary>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>A Task that completes once the overview is loaded.</returns>
    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        if (Request.Query.ContainsKey(SignedOutParameter))
        {
            StatusMessage = SignedOutMessage;
        }
        else if (Request.Query.ContainsKey(SignedOutOthersParameter))
        {
            StatusMessage = SignedOutOthersMessage;
        }

        var userId = User.GetUserId();

        SecondFactors = await getAccountSecurityService.ExecuteAsync(userId, cancellationToken);
        Mfa = await getMfaStatusService.ExecuteAsync(userId, cancellationToken);
        ExternalAccounts = await getExternalIdentitiesService.ExecuteAsync(userId, cancellationToken);
        SignInMethods = await getSignInMethodsService.ExecuteAsync(userId, cancellationToken);

        var currentSessionId = CurrentSessionId;

        Sessions = [.. (await getUserSessionsService.ExecuteAsync(userId, cancellationToken))
            .OrderByDescending(session => session.Id == currentSessionId)];
    }

    /// <summary>
    ///     Signs out of another device: ends its Session and the tokens of the applications used in it.
    /// </summary>
    /// <param name="sessionId">Id of the Session.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>
    ///     The page with a confirmation; 404 Not Found if the User has no such Session, 400 Bad Request for the Session
    ///     of the request.
    /// </returns>
    public async Task<IActionResult> OnPostSignOutAsync([FromForm] Guid sessionId, CancellationToken cancellationToken)
    {
        var result = await signOutSessionService.ExecuteAsync(User.GetUserId(), CurrentSessionId, sessionId, cancellationToken);

        return result switch
        {
            SignOutSessionResult.SignedOut => LocalRedirect($"{PagePath}?{SignedOutParameter}"),
            SignOutSessionResult.CurrentSession => BadRequest(),
            _ => NotFound()
        };
    }

    /// <summary>
    ///     Signs out of all other devices. This one stays signed in.
    /// </summary>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>The page with a confirmation.</returns>
    public async Task<IActionResult> OnPostSignOutOthersAsync(CancellationToken cancellationToken)
    {
        await signOutOtherSessionsService.ExecuteAsync(User.GetUserId(), CurrentSessionId, cancellationToken);

        return LocalRedirect($"{PagePath}?{SignedOutOthersParameter}");
    }

    /// <summary>
    ///     How the User signed in to a Session, as names to show, e.g. "Password".
    /// </summary>
    /// <param name="session">The Session.</param>
    /// <returns>The names of the methods, to be localized; "mfa" only says that a passkey counted as both steps, so it is left out.</returns>
    public IReadOnlyList<string> MethodNames(UserSessionResponse session)
    {
        ArgumentNullException.ThrowIfNull(session);

        return [.. session.AuthenticationMethods
            .Where(method => method != Core.Domain.AuthenticationMethods.MultiFactor)
            .Select(DisplayName)];
    }

    private string DisplayName(string method)
    {
        if (method == Core.Domain.AuthenticationMethods.Password)
        {
            return "Password";
        }

        if (method == Core.Domain.AuthenticationMethods.EmailCode)
        {
            return "Email";
        }

        if (method == Core.Domain.AuthenticationMethods.Federated)
        {
            return "Linked account";
        }

        return SecondFactors.FirstOrDefault(factor => factor.Methods.Contains(method))?.DisplayName ?? method;
    }
}
