// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.Collections.Concurrent;
using System.Globalization;
using System.Resources;

using Authora.Core.Domain.Enums;
using Authora.Core.Telemetry;

namespace Authora.Core.Application.Email;

/// <summary>
///     What an email shows where the texts end: nothing, a button with a link, or a code.
/// </summary>
public enum EmailAction
{
    /// <summary>The email only informs.</summary>
    None = 0,

    /// <summary>A button and the plain link below it, both inserted by Authora.</summary>
    Link = 1,

    /// <summary>A code, inserted by Authora.</summary>
    Code = 2
}

/// <summary>
///     The texts of an email. They contain placeholders, see <see cref="EmailPlaceholders"/>.
/// </summary>
/// <param name="Subject" example="Reset your password">The subject line.</param>
/// <param name="Intro" example="Hello {{user.firstName}}, someone asked to reset the password of your account {{user.email}}.">The text before the link or code, with the greeting. Paragraphs are separated by an empty line.</param>
/// <param name="ButtonText" example="Choose a new password">The text of the button, or null for an email without a link.</param>
/// <param name="Outro" example="If you did not ask for this, ignore this email.">The text after the link or code.</param>
public sealed record EmailTexts(string Subject, string Intro, string? ButtonText, string Outro);

/// <summary>
///     An email Authora sends.
/// </summary>
/// <param name="Type">The email.</param>
/// <param name="ResourceName">The prefix of its texts in the resources, e.g. <c>password-reset</c>.</param>
/// <param name="Purpose">The purpose for the metric <c>authora.email.sent</c>, see <see cref="AuthoraMetrics.EmailPurposes"/>.</param>
/// <param name="Action">What Authora inserts between the texts.</param>
/// <param name="GreetsByName">Whether the greeting contains the first name of the recipient.</param>
public sealed record EmailDefinition(
    EmailType Type,
    string ResourceName,
    string Purpose,
    EmailAction Action,
    bool GreetsByName = true)
{
    /// <summary>
    ///     Whether the email has a button, so a button text.
    /// </summary>
    public bool HasButton => Action == EmailAction.Link;

    /// <summary>
    ///     The texts in a language. A text without a translation is the one of the neutral language
    ///     (<see cref="EmailCatalog.NeutralLanguage"/>).
    /// </summary>
    /// <param name="language">The language, e.g. <c>de</c>.</param>
    /// <returns>The texts.</returns>
    public EmailTexts TextsFor(string language) => EmailCatalog.GetTexts(this, language);
}

/// <summary>
///     The emails Authora sends. Their texts are in the resources <c>Resources/EmailTexts.resx</c> (English) and its
///     translations, e.g. <c>EmailTexts.de.resx</c>.
/// </summary>
public static class EmailCatalog
{
    /// <summary>
    ///     The language of the neutral texts, which a missing translation falls back to.
    /// </summary>
    public const string NeutralLanguage = "en";

    private static readonly ConcurrentDictionary<(EmailType Type, string Language), EmailTexts> Texts = new();

    private static readonly IReadOnlyDictionary<EmailType, EmailDefinition> Definitions = new EmailDefinition[]
    {
        new(EmailType.PasswordReset, "password-reset", AuthoraMetrics.EmailPurposes.PasswordReset, EmailAction.Link),
        new(EmailType.Invitation, "invitation", AuthoraMetrics.EmailPurposes.Invitation, EmailAction.Link),
        new(EmailType.InvitationWithoutPassword, "invitation-without-password", AuthoraMetrics.EmailPurposes.Invitation, EmailAction.Link),
        new(EmailType.EmailVerification, "email-verification", AuthoraMetrics.EmailPurposes.EmailVerification, EmailAction.Link),
        new(EmailType.PasswordChanged, "password-changed", AuthoraMetrics.EmailPurposes.PasswordChanged, EmailAction.None),
        new(EmailType.PasswordWasReset, "password-was-reset", AuthoraMetrics.EmailPurposes.PasswordWasReset, EmailAction.None),
        new(EmailType.EmailChanged, "email-changed", AuthoraMetrics.EmailPurposes.EmailChanged, EmailAction.None),
        new(EmailType.SignInCode, "sign-in-code", AuthoraMetrics.EmailPurposes.SignInCode, EmailAction.Code),

        // Without the name: a stranger may have entered it, see EmailContents.Registration.
        new(EmailType.Registration, "registration", AuthoraMetrics.EmailPurposes.Registration, EmailAction.Link, GreetsByName: false),

        new(EmailType.AlreadyRegistered, "already-registered", AuthoraMetrics.EmailPurposes.AlreadyRegistered, EmailAction.Link),
        new(EmailType.AccountApproved, "account-approved", AuthoraMetrics.EmailPurposes.AccountApproved, EmailAction.Link),
        new(EmailType.AccountDeleted, "account-deleted", AuthoraMetrics.EmailPurposes.AccountDeleted, EmailAction.None)
    }.ToDictionary(definition => definition.Type);

    /// <summary>
    ///     Gets the definition of an email.
    /// </summary>
    /// <param name="type">The email.</param>
    /// <returns>The definition.</returns>
    public static EmailDefinition Get(EmailType type) => Definitions[type];

    /// <summary>
    ///     The texts of an email in a language, read from the resources once.
    /// </summary>
    internal static EmailTexts GetTexts(EmailDefinition definition, string language)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentException.ThrowIfNullOrWhiteSpace(language);

        return Texts.GetOrAdd((definition.Type, language), key => new EmailTexts(
            EmailResources.Get($"{definition.ResourceName}.Subject", key.Language),
            EmailResources.Get(definition.GreetsByName ? "Greeting" : "Greeting.WithoutName", key.Language) + "\n\n" + EmailResources.Get($"{definition.ResourceName}.Intro", key.Language),
            definition.HasButton ? EmailResources.Get($"{definition.ResourceName}.ButtonText", key.Language) : null,
            EmailResources.Get($"{definition.ResourceName}.Outro", key.Language)));
    }
}

/// <summary>
///     Reads the built-in texts of the emails, see <see cref="EmailCatalog"/>.
/// </summary>
internal static class EmailResources
{
    private static readonly ResourceManager Manager = new("Authora.Core.Resources.EmailTexts", typeof(EmailResources).Assembly);

    /// <summary>
    ///     Gets a text in a language, or in the neutral language if it has no translation. Line breaks become
    ///     <c>\n</c>.
    /// </summary>
    /// <param name="name">The name of the text, e.g. <c>password-reset.Subject</c>.</param>
    /// <param name="language">The language, e.g. <c>de</c>.</param>
    /// <returns>The text.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the neutral resources lack the text.</exception>
    public static string Get(string name, string language)
    {
        var text = Manager.GetString(name, Culture(language))
            ?? throw new InvalidOperationException($"The email text '{name}' is missing in the resources.");

        return text.Replace("\r\n", "\n", StringComparison.Ordinal);
    }

    /// <summary>
    ///     The culture of a language, e.g. for formatting numbers and dates.
    /// </summary>
    /// <param name="language">The language, e.g. <c>de</c>.</param>
    /// <returns>The culture, or the invariant culture for an unknown language.</returns>
    public static CultureInfo Culture(string language)
    {
        try
        {
            return CultureInfo.GetCultureInfo(language);
        }
        catch (CultureNotFoundException)
        {
            return CultureInfo.InvariantCulture;
        }
    }
}
