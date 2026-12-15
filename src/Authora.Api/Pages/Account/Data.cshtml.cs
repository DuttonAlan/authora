// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

using Authora.Api.Authentication;
using Authora.Api.Authorization;
using Authora.Api.RateLimiting;
using Authora.Core.Application.Account.ExportData;
using Authora.Core.Application.Registration.Get;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;

namespace Authora.Api.Pages.Account;

/// <summary>
///     The page where a signed-in User downloads the data Authora keeps about them as a JSON file, and finds the way to
///     delete their account. Users who are not signed in are sent to the sign-in page first.
/// </summary>
/// <remarks>
///     Requires a recent authentication, and a second factor in the Session if the User has one, like deleting the
///     account. Downloading is rate limited per User, because every export reads all their data.
/// </remarks>
/// <param name="exportAccountDataService">The Service to collect the data.</param>
/// <param name="getRegistrationPolicyService">Tells whether Users can delete their account.</param>
[Authorize(Policy = AuthorizationPolicies.RecentAuthentication)]
[EnableRateLimiting(RateLimitPolicies.DataExport)]
public sealed class DataModel(
    ExportAccountDataService exportAccountDataService,
    GetRegistrationPolicyService getRegistrationPolicyService) : PageModel
{
    /// <summary>
    ///     Path of the page.
    /// </summary>
    public const string PagePath = "/account/data";

    /// <summary>
    ///     The content type of the download.
    /// </summary>
    public const string ContentType = "application/json";

    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    /// <summary>
    ///     Whether the page links to the deletion of the account.
    /// </summary>
    public bool CanDeleteAccount { get; private set; }

    /// <summary>
    ///     Whether the User must complete their second factor in this Session first.
    /// </summary>
    public bool NeedsStepUp { get; private set; }

    /// <summary>
    ///     The step-up that comes back to this page.
    /// </summary>
    public string StepUpUrl => $"{StepUpModel.PagePath}?returnUrl={Uri.EscapeDataString(PagePath)}";

    /// <summary>
    ///     Shows what the download contains, or what the User must do first.
    /// </summary>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>The page, or a redirect to sign in again.</returns>
    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        return await ShowAsync(await exportAccountDataService.CheckAsync(User.GetUserId(), User.GetSessionId(), cancellationToken), cancellationToken);
    }

    /// <summary>
    ///     Sends the data of the User as a JSON file.
    /// </summary>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>The file, or what the User must do first.</returns>
    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        var (status, export) = await exportAccountDataService.ExecuteAsync(User.GetUserId(), User.GetSessionId(), cancellationToken);

        if (export is null)
        {
            return await ShowAsync(status, cancellationToken);
        }

        var fileName = $"account-data-{export.ExportedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.json";

        Response.ContentType = ContentType;
        Response.Headers.ContentDisposition = $"attachment; filename=\"{fileName}\"";

        // Written while the audit events are read, so neither they nor the file are held in memory at once.
        await JsonSerializer.SerializeAsync(Response.Body, export, SerializerOptions, cancellationToken);

        return new EmptyResult();
    }

    private async Task<IActionResult> ShowAsync(ExportAccountDataStatus status, CancellationToken cancellationToken)
    {
        if (status == ExportAccountDataStatus.SessionEnded)
        {
            SessionCookie.Delete(Response);

            return Redirect($"{Request.PathBase}{SessionAuthenticationHandler.SignInPath}?returnUrl={Uri.EscapeDataString($"{Request.PathBase}{PagePath}")}");
        }

        if (status == ExportAccountDataStatus.SignInRequired)
        {
            // Sign in again, then come back here.
            return Forbid();
        }

        NeedsStepUp = status == ExportAccountDataStatus.StepUpRequired;
        CanDeleteAccount = (await getRegistrationPolicyService.ExecuteAsync(cancellationToken)).AllowAccountDeletion;

        return Page();
    }
}
