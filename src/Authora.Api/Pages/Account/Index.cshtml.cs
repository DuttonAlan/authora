// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.ComponentModel.DataAnnotations;
using System.Globalization;

using Authora.Api.Authentication;
using Authora.Core.Application.Account.Profile;
using Authora.Core.Application.Account.RequestEmailVerification;
using Authora.Core.Application.Exceptions;
using Authora.Core.Application.Localization;
using Authora.Core.Application.Registration.Get;
using Authora.Core.Application.UserAttributes;
using DomainUser = Authora.Core.Domain.Entities.User;
using Authora.Core.Domain.Exceptions;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Authora.Api.Pages.Account;

/// <summary>
///     The account page of a signed-in User: their name and language, which they change here, and their Email, which
///     they change at <see cref="ChangeEmailModel"/>. Users who are not signed in are sent to the sign-in page first.
/// </summary>
/// <param name="getProfileService">The Service to load the name and Email of the User.</param>
/// <param name="updateProfileService">The Service to change the name of the User.</param>
/// <param name="updateProfileAttributesService">The Service to change the custom attributes of the User.</param>
/// <param name="requestEmailVerificationService">Tells whether the page offers a new email verification link.</param>
/// <param name="updateLanguageService">The Service to change the language of the User.</param>
/// <param name="languages">The offered languages.</param>
/// <param name="getRegistrationPolicyService">Tells whether the page offers to delete the account.</param>
[Authorize]
public sealed class AccountModel(
    GetProfileService getProfileService,
    UpdateProfileService updateProfileService,
    UpdateProfileAttributesService updateProfileAttributesService,
    RequestEmailVerificationService requestEmailVerificationService,
    UpdateLanguageService updateLanguageService,
    SupportedLanguages languages,
    GetRegistrationPolicyService getRegistrationPolicyService) : PageModel
{
    /// <summary>
    ///     Path of the page.
    /// </summary>
    public const string PagePath = "/account";

    /// <summary>
    ///     The message after the name was saved.
    /// </summary>
    public const string SavedMessage = "Your name was saved.";

    /// <summary>
    ///     The message after the custom attributes were saved.
    /// </summary>
    public const string AttributesSavedMessage = "Your information was saved.";

    /// <summary>
    ///     The message after the language was saved.
    /// </summary>
    public const string LanguageSavedMessage = "Your language was saved.";

    /// <summary>
    ///     The query parameter that shows <see cref="LanguageSavedMessage"/>, after the redirect that shows the page in
    ///     the new language.
    /// </summary>
    public const string LanguageSavedParameter = "language-saved";

    /// <summary>
    ///     The message when the User was changed at the same time, e.g. in another tab.
    /// </summary>
    public const string ConflictMessage = "Your account was changed at the same time. Please try again.";

    /// <summary>
    ///     The new First Name.
    /// </summary>
    [BindProperty]
    [Required(ErrorMessage = "Enter your first name.")]
    [StringLength(DomainUser.NameMaxLength, ErrorMessage = "The first name must not be longer than {1} characters.")]
    public string FirstName { get; set; } = string.Empty;

    /// <summary>
    ///     The new Last Name.
    /// </summary>
    [BindProperty]
    [Required(ErrorMessage = "Enter your last name.")]
    [StringLength(DomainUser.NameMaxLength, ErrorMessage = "The last name must not be longer than {1} characters.")]
    public string LastName { get; set; } = string.Empty;

    /// <summary>
    ///     The Names of the custom attributes sent by the form, see <see cref="OnPostAttributesAsync"/>.
    /// </summary>
    [BindProperty]
    public List<string> AttributeNames { get; set; } = [];

    /// <summary>
    ///     The values of the custom attributes sent by the form, in the order of <see cref="AttributeNames"/>.
    /// </summary>
    [BindProperty]
    public List<string?> AttributeValues { get; set; } = [];

    /// <summary>
    ///     The offered languages, each with its name in itself, e.g. <c>Deutsch</c>.
    /// </summary>
    public IReadOnlyList<KeyValuePair<string, string>> Languages { get; } = [.. languages.All.Select(language => new KeyValuePair<string, string>(
        language,
        CultureInfo.GetCultureInfo(language).TextInfo.ToTitleCase(CultureInfo.GetCultureInfo(language).NativeName)))];

    /// <summary>
    ///     The profile of the User as it is stored.
    /// </summary>
    public ProfileResponse Profile { get; private set; } = null!;

    /// <summary>
    ///     Whether the User may ask for a new link to confirm their Email.
    /// </summary>
    public bool CanRequestEmailVerification { get; private set; }

    /// <summary>
    ///     Whether the User may delete their account, see <see cref="DeleteAccountModel"/>.
    /// </summary>
    public bool CanDeleteAccount { get; private set; }

    /// <summary>
    ///     The confirmation to show, or null.
    /// </summary>
    public string? StatusMessage { get; private set; }

    /// <summary>
    ///     The error to show, or null.
    /// </summary>
    public string? ErrorMessage { get; private set; }

    /// <summary>
    ///     The values of the custom attributes as the User typed them, after an error, or null.
    /// </summary>
    public IReadOnlyDictionary<string, string?>? EnteredAttributes { get; private set; }

    /// <summary>
    ///     Shows the name and Email of the User.
    /// </summary>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>A Task that completes once the page is loaded.</returns>
    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        await LoadAsync(cancellationToken);

        if (Request.Query.ContainsKey(LanguageSavedParameter))
        {
            StatusMessage = LanguageSavedMessage;
        }

        FirstName = Profile.FirstName;
        LastName = Profile.LastName;
    }

    /// <summary>
    ///     Saves the name of the User.
    /// </summary>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>The page with a confirmation or an error.</returns>
    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        if (ModelState.IsValid)
        {
            try
            {
                if (await updateProfileService.ExecuteAsync(User.GetUserId(), new UpdateProfileRequest(FirstName, LastName), cancellationToken))
                {
                    StatusMessage = SavedMessage;
                }
            }
            catch (DomainValidationException exception)
            {
                ErrorMessage = exception.Reason;
            }
            catch (ConflictException)
            {
                ErrorMessage = ConflictMessage;
            }
        }
        else
        {
            ErrorMessage = ModelState.Values.SelectMany(entry => entry.Errors).First().ErrorMessage;
        }

        await LoadAsync(cancellationToken);

        // After a save, show the names as stored (trimmed); after an error, what the User typed.
        if (ErrorMessage is null)
        {
            ModelState.Clear();
            FirstName = Profile.FirstName;
            LastName = Profile.LastName;
        }

        return Page();
    }

    /// <summary>
    ///     Saves the language of the User, or that the pages follow the browser, and shows the page in it. The
    ///     language of a request is chosen before its page runs, so the page is shown again after a redirect.
    /// </summary>
    /// <param name="language">One of the <see cref="Languages"/>, or empty for the browser's language.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>A redirect to the page with a confirmation, or the page with an error.</returns>
    public async Task<IActionResult> OnPostLanguageAsync([FromForm] string? language, CancellationToken cancellationToken)
    {
        try
        {
            await updateLanguageService.ExecuteAsync(User.GetUserId(), language, cancellationToken);

            return LocalRedirect($"{PagePath}?{LanguageSavedParameter}");
        }
        catch (DomainValidationException exception)
        {
            ErrorMessage = exception.Reason;
        }
        catch (ConflictException)
        {
            ErrorMessage = ConflictMessage;
        }

        // Only the language form was sent, so the names are the stored ones.
        ModelState.Clear();
        await LoadAsync(cancellationToken);
        FirstName = Profile.FirstName;
        LastName = Profile.LastName;

        return Page();
    }

    /// <summary>
    ///     Saves the custom attributes the User may edit, sent as <see cref="AttributeNames"/> and
    ///     <see cref="AttributeValues"/> in the same order.
    /// </summary>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>The page with a confirmation or an error.</returns>
    public async Task<IActionResult> OnPostAttributesAsync(CancellationToken cancellationToken)
    {
        if (AttributeNames.Count != AttributeValues.Count || AttributeNames.Count > UserAttributeValues.MaxCount)
        {
            return BadRequest();
        }

        var texts = new Dictionary<string, string?>(StringComparer.Ordinal);

        for (var index = 0; index < AttributeNames.Count; index++)
        {
            texts[AttributeNames[index]] = AttributeValues[index];
        }

        try
        {
            if (await updateProfileAttributesService.ExecuteAsync(User.GetUserId(), texts, cancellationToken))
            {
                StatusMessage = AttributesSavedMessage;
            }
        }
        catch (DomainValidationException exception)
        {
            ErrorMessage = exception.Reason;
        }
        catch (ConflictException)
        {
            ErrorMessage = ConflictMessage;
        }

        // Only the attributes were sent, so the names are the stored ones.
        ModelState.Clear();
        await LoadAsync(cancellationToken);
        FirstName = Profile.FirstName;
        LastName = Profile.LastName;

        // After an error, show what the User typed.
        if (ErrorMessage is not null)
        {
            EnteredAttributes = texts;
        }

        return Page();
    }

    /// <summary>
    ///     The text to show in the input of an attribute: what the User typed after an error, otherwise the stored value.
    /// </summary>
    /// <param name="attribute">The attribute.</param>
    /// <returns>The text.</returns>
    public string AttributeText(ProfileAttribute attribute)
    {
        ArgumentNullException.ThrowIfNull(attribute);

        return EnteredAttributes is not null && EnteredAttributes.TryGetValue(attribute.Name, out var text)
            ? text ?? string.Empty
            : attribute.Text;
    }

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();

        Profile = await getProfileService.ExecuteAsync(userId, cancellationToken);
        CanRequestEmailVerification = await requestEmailVerificationService.CanRequestAsync(userId, cancellationToken);
        CanDeleteAccount = (await getRegistrationPolicyService.ExecuteAsync(cancellationToken)).AllowAccountDeletion;
    }
}
