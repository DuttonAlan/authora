// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

using Authora.Api.Authentication;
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
///     Downloading is rate limited per User, because every export reads all their data.
/// </remarks>
/// <param name="exportAccountDataService">The Service to collect the data.</param>
/// <param name="getRegistrationPolicyService">Tells whether Users can delete their account.</param>
[Authorize]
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
    ///     Shows what the download contains.
    /// </summary>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>A Task that completes once the page is loaded.</returns>
    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        CanDeleteAccount = (await getRegistrationPolicyService.ExecuteAsync(cancellationToken)).AllowAccountDeletion;
    }

    /// <summary>
    ///     Sends the data of the User as a JSON file.
    /// </summary>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>The file, or the sign-in page if the Session ended.</returns>
    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        var export = await exportAccountDataService.ExecuteAsync(User.GetUserId(), User.GetSessionId(), cancellationToken);

        if (export is null)
        {
            SessionCookie.Delete(Response);

            return Redirect($"{Request.PathBase}{SessionAuthenticationHandler.SignInPath}?returnUrl={Uri.EscapeDataString($"{Request.PathBase}{PagePath}")}");
        }

        var fileName = $"account-data-{export.ExportedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.json";

        Response.ContentType = ContentType;
        Response.Headers.ContentDisposition = $"attachment; filename=\"{fileName}\"";

        // Written while the audit events are read, so neither they nor the file are held in memory at once.
        await JsonSerializer.SerializeAsync(Response.Body, export, SerializerOptions, cancellationToken);

        return new EmptyResult();
    }
}
