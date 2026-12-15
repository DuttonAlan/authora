// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

using Authora.Core.Domain.Enums;
using Authora.Core.Domain.Exceptions;

namespace Authora.Core.Domain.Entities;

/// <summary>
///     The definition of a custom attribute of Users, e.g. a department or an employee number, which an administrator
///     defines and Scopes release to applications as a claim.
/// </summary>
/// <remarks>
///     <para>
///         The values are stored with each User (<see cref="User.Attributes"/>) under the <see cref="Name"/>, which is
///         also the name of the claim. <see cref="Normalize(JsonElement)"/> validates a value against the definition,
///         so a User only ever gets values that matched it when they were set.
///     </para>
///     <para>
///         <see cref="Name"/> and <see cref="Type"/> cannot be changed: applications rely on the claim, and the stored
///         values were validated for the type. The other rules can change; they apply to values set afterwards.
///     </para>
/// </remarks>
public sealed class UserAttribute
{
    /// <summary>
    ///     Maximum length of the Name, the same as for Scope Names.
    /// </summary>
    public const int NameMaxLength = Scope.NameMaxLength;

    /// <summary>
    ///     Maximum length of the Display Name.
    /// </summary>
    public const int DisplayNameMaxLength = 100;

    /// <summary>
    ///     Maximum length of the Description.
    /// </summary>
    public const int DescriptionMaxLength = 500;

    /// <summary>
    ///     Maximum length of the Pattern.
    /// </summary>
    public const int PatternMaxLength = 500;

    /// <summary>
    ///     Maximum length of a text value, and of each entry of a list. <see cref="MaxLength"/> can only lower it.
    /// </summary>
    public const int ValueMaxLength = 1000;

    /// <summary>
    ///     Maximum number of entries of a <see cref="UserAttributeType.StringList"/> value.
    /// </summary>
    public const int MaxListEntries = 100;

    /// <summary>
    ///     The format of a <see cref="UserAttributeType.Date"/> value.
    /// </summary>
    public const string DateFormat = "yyyy-MM-dd";

    /// <summary>
    ///     Maximum length of all entries of a <see cref="UserAttributeType.StringList"/> value together: the list is
    ///     loaded with the User and copied into every token that releases it.
    /// </summary>
    public const int ListMaxLength = 10_000;

    // A badly written Pattern must not block a request for long: the limit for one text, and the one after which no
    // further entry of a list is matched.
    private static readonly TimeSpan PatternTimeout = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan ListPatternBudget = TimeSpan.FromMilliseconds(250);

    // The claim types of WS-Federation and .NET as full names, e.g. ".../identity/claims/role", which .NET
    // applications read without any mapping.
    private static readonly string[] ReservedPrefixes = ["http://schemas.microsoft.com/", "http://schemas.xmlsoap.org/"];

    /// <summary>
    ///     Claim names a custom attribute cannot have, compared case-insensitively: the registered claims of JWTs
    ///     (RFC 7519) and ID Tokens, the standard claims of OpenID Connect (OpenID Connect Core 1.0, Section 5.1),
    ///     the members of introspection responses (RFC 7662) and the claims Authora adds itself, e.g. <c>roles</c>
    ///     and <c>groups</c>. A custom attribute must never override or impersonate them. Also the names that
    ///     applications commonly treat as identity or authorization although no standard defines them, e.g.
    ///     <c>role</c>, which .NET maps to the same claim as <c>roles</c>.
    /// </summary>
    public static readonly IReadOnlySet<string> ReservedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        // RFC 7519, Section 4.1, and JWT headers that are sometimes copied into claims.
        "iss", "sub", "aud", "exp", "nbf", "iat", "jti", "typ", "cty",

        // OpenID Connect Core 1.0, Sections 2, 3.3.2.11 and 5.6.2.
        "auth_time", "nonce", "acr", "amr", "azp", "at_hash", "c_hash", "s_hash", "sid", "sub_jwk",
        "_claim_names", "_claim_sources",

        // OpenID Connect Core 1.0, Section 5.1.
        "name", "given_name", "family_name", "middle_name", "nickname", "preferred_username", "profile", "picture",
        "website", "email", "email_verified", "gender", "birthdate", "zoneinfo", "locale", "phone_number",
        "phone_number_verified", "address", "updated_at",

        // Logout Tokens (OpenID Connect Back-Channel Logout 1.0, Section 2.4).
        "events",

        // RFC 7662 (introspection), RFC 9068 (JWT Access Tokens), RFC 9449 (DPoP), RFC 8693 (token exchange),
        // RFC 9396 (rich authorization requests) and the claims Authora adds for applications.
        "active", "token_type", "username", "client_id", "scope", "cnf", "act", "may_act", "authorization_details",
        "roles", "groups", "entitlements",

        // Read as authorization or identity by common frameworks, e.g. the default claim mapping of .NET, and the
        // tokens of Microsoft Entra ID. No list can cover every application.
        "role", "group", "permission", "permissions", "scp", "scopes", "is_admin",
        "nameid", "unique_name", "upn", "oid", "tid"
    };

    private UserAttribute()
    {
    }

    /// <summary>
    ///     Id of the attribute.
    /// </summary>
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    /// <summary>
    ///     Unique Name of the attribute, which is also the name of its claim, e.g. <c>department</c>. Case-sensitive,
    ///     the characters of a Scope Name (<see cref="Scope.NamePattern"/>), and none of the <see cref="ReservedNames"/>.
    ///     Cannot be changed after creation, because applications read the claim.
    /// </summary>
    public string Name { get; private set; } = null!;

    /// <summary>
    ///     Human-readable Name of the attribute, shown on the account page and in the admin interface.
    /// </summary>
    public string DisplayName { get; private set; } = null!;

    /// <summary>
    ///     Optional Description of the attribute, shown as help on the account page and in the admin interface.
    /// </summary>
    public string? Description { get; private set; }

    /// <summary>
    ///     The type of the values. Cannot be changed after creation.
    /// </summary>
    public UserAttributeType Type { get; private set; }

    /// <summary>
    ///     Optional regular expression (.NET syntax) that a text value, or each entry of a list, must match as a whole,
    ///     e.g. <c>[A-Z]{2}-\d{4}</c>. Only for <see cref="UserAttributeType.String"/> and
    ///     <see cref="UserAttributeType.StringList"/>.
    /// </summary>
    public string? Pattern { get; private set; }

    /// <summary>
    ///     Optional maximum length of a text value, or of each entry of a list, at most <see cref="ValueMaxLength"/>.
    ///     Only for <see cref="UserAttributeType.String"/> and <see cref="UserAttributeType.StringList"/>.
    /// </summary>
    public int? MaxLength { get; private set; }

    /// <summary>
    ///     Whether Users may set the value themselves on their account page. Otherwise only administrators can.
    /// </summary>
    public bool IsUserEditable { get; private set; }

    /// <summary>
    ///     Point in time (UTC) when the attribute was created.
    /// </summary>
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;

    /// <summary>
    ///     Point in time (UTC) when the attribute was last modified, or <see langword="null"/> if it was never modified.
    /// </summary>
    public DateTime? ModifiedAt { get; set; }

    /// <summary>
    ///     Whether the values are texts, which <see cref="Pattern"/> and <see cref="MaxLength"/> apply to.
    /// </summary>
    public bool IsText => Type is UserAttributeType.String or UserAttributeType.StringList;

    /// <summary>
    ///     Creates a new attribute.
    /// </summary>
    /// <param name="name">The unique Name, which is also the claim name.</param>
    /// <param name="displayName">The human-readable Name.</param>
    /// <param name="type">The type of the values.</param>
    /// <returns>The created attribute.</returns>
    /// <exception cref="DomainValidationException">
    ///     Thrown when a value is empty or too long, the Name has an invalid format or is reserved, or the type is unknown.
    /// </exception>
    public static UserAttribute Create(string name, string displayName, UserAttributeType type)
    {
        DomainValidationException.ThrowIfNullOrWhiteSpace(name);

        var trimmed = name.Trim();

        if (!Scope.IsValidName(trimmed))
        {
            throw new DomainValidationException(
                $"Name must be at most {NameMaxLength} characters and only contain printable ASCII characters except space, '\"' and '\\'.",
                nameof(name));
        }

        if (ReservedNames.Contains(trimmed) || ReservedPrefixes.Any(prefix => trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
        {
            throw new DomainValidationException(
                $"The Name '{trimmed}' is reserved: it is a claim of OpenID Connect, OAuth or Authora, or applications commonly use it for authorization.",
                nameof(name));
        }

        if (!Enum.IsDefined(type))
        {
            throw new DomainValidationException("The type is unknown.", nameof(type));
        }

        var attribute = new UserAttribute
        {
            Name = trimmed,
            Type = type
        };

        attribute.SetDisplayName(displayName);

        return attribute;
    }

    /// <summary>
    ///     Sets the human-readable Name.
    /// </summary>
    /// <param name="displayName">The new Display Name.</param>
    /// <exception cref="DomainValidationException">Thrown when the Display Name is empty or too long.</exception>
    public void SetDisplayName(string displayName)
    {
        DomainValidationException.ThrowIfNullOrWhiteSpace(displayName);

        var trimmed = displayName.Trim();

        if (trimmed.Length > DisplayNameMaxLength)
        {
            throw new DomainValidationException($"Display Name must not be longer than {DisplayNameMaxLength} characters.", nameof(displayName));
        }

        DisplayName = trimmed;
    }

    /// <summary>
    ///     Sets the Description. An empty Description removes it.
    /// </summary>
    /// <param name="description">The new Description, or null or empty to remove it.</param>
    /// <exception cref="DomainValidationException">Thrown when the Description is too long.</exception>
    public void SetDescription(string? description)
    {
        var trimmed = description?.Trim();

        if (trimmed?.Length > DescriptionMaxLength)
        {
            throw new DomainValidationException($"Description must not be longer than {DescriptionMaxLength} characters.", nameof(description));
        }

        Description = string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    /// <summary>
    ///     Sets the regular expression that text values must match. An empty Pattern removes it.
    /// </summary>
    /// <param name="pattern">The new Pattern, or null or empty to remove it.</param>
    /// <exception cref="DomainValidationException">
    ///     Thrown when the Pattern is too long or not a valid regular expression, or the attribute holds no texts.
    /// </exception>
    public void SetPattern(string? pattern)
    {
        if (string.IsNullOrEmpty(pattern))
        {
            Pattern = null;
            return;
        }

        if (!IsText)
        {
            throw new DomainValidationException("Only attributes with texts can have a Pattern.", nameof(pattern));
        }

        if (pattern.Length > PatternMaxLength)
        {
            throw new DomainValidationException($"Pattern must not be longer than {PatternMaxLength} characters.", nameof(pattern));
        }

        try
        {
            _ = new Regex(WholeValue(pattern), RegexOptions.CultureInvariant, PatternTimeout);
        }
        catch (ArgumentException)
        {
            throw new DomainValidationException("Pattern is not a valid regular expression.", nameof(pattern));
        }

        Pattern = pattern;
    }

    /// <summary>
    ///     Sets the maximum length of text values.
    /// </summary>
    /// <param name="maxLength">The new maximum length, or null for <see cref="ValueMaxLength"/>.</param>
    /// <exception cref="DomainValidationException">Thrown when the length is out of range, or the attribute holds no texts.</exception>
    public void SetMaxLength(int? maxLength)
    {
        if (maxLength is null)
        {
            MaxLength = null;
            return;
        }

        if (!IsText)
        {
            throw new DomainValidationException("Only attributes with texts can have a maximum length.", nameof(maxLength));
        }

        if (maxLength is < 1 or > ValueMaxLength)
        {
            throw new DomainValidationException($"Maximum length must be between 1 and {ValueMaxLength}.", nameof(maxLength));
        }

        MaxLength = maxLength;
    }

    /// <summary>
    ///     Sets whether Users may set the value themselves on their account page.
    /// </summary>
    /// <param name="isUserEditable">True if Users may set it.</param>
    public void SetUserEditable(bool isUserEditable)
    {
        IsUserEditable = isUserEditable;
    }

    /// <summary>
    ///     Validates a value against the definition and returns it in its stored form: texts trimmed, numbers as
    ///     decimals, empty list entries left out.
    /// </summary>
    /// <param name="value">The value as JSON.</param>
    /// <returns>
    ///     The value to store, or <see langword="null"/> if it means "no value": JSON <c>null</c>, an empty text or an
    ///     empty list.
    /// </returns>
    /// <exception cref="DomainValidationException">Thrown when the value does not fit the definition.</exception>
    public JsonElement? Normalize(JsonElement value)
    {
        if (value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return null;
        }

        switch (Type)
        {
            case UserAttributeType.String:
            {
                var text = value.ValueKind == JsonValueKind.String
                    ? CheckText(GetText(value))
                    : throw Invalid("must be a text");

                return text is null ? null : JsonSerializer.SerializeToElement(text);
            }

            case UserAttributeType.Number:
                if (value.ValueKind != JsonValueKind.Number || !value.TryGetDecimal(out var number))
                {
                    throw Invalid("must be a number");
                }

                return JsonSerializer.SerializeToElement(number);

            case UserAttributeType.Boolean:
                return value.ValueKind is JsonValueKind.True or JsonValueKind.False
                    ? JsonSerializer.SerializeToElement(value.GetBoolean())
                    : throw Invalid("must be true or false");

            case UserAttributeType.Date:
            {
                if (value.ValueKind != JsonValueKind.String)
                {
                    throw Invalid($"must be a date in the format {DateFormat.ToUpperInvariant()}");
                }

                var text = GetText(value).Trim();

                if (text.Length == 0)
                {
                    return null;
                }

                return DateOnly.TryParseExact(text, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                    ? JsonSerializer.SerializeToElement(date.ToString(DateFormat, CultureInfo.InvariantCulture))
                    : throw Invalid($"must be a date in the format {DateFormat.ToUpperInvariant()}");
            }

            case UserAttributeType.StringList:
            {
                if (value.ValueKind != JsonValueKind.Array)
                {
                    throw Invalid("must be a list of texts");
                }

                var entries = ReadEntries(value);
                var started = Stopwatch.GetTimestamp();

                foreach (var entry in entries)
                {
                    if (Stopwatch.GetElapsedTime(started) > ListPatternBudget)
                    {
                        throw Invalid(PatternTooSlow);
                    }

                    CheckText(entry);
                }

                return entries.Count == 0 ? null : JsonSerializer.SerializeToElement(entries);
            }

            default:
                throw new InvalidOperationException($"Unknown attribute type {Type}.");
        }
    }

    /// <summary>
    ///     Converts a value as a User typed it in a form into JSON and validates it, see <see cref="Normalize(JsonElement)"/>.
    /// </summary>
    /// <param name="text">
    ///     The text: <c>true</c> or <c>false</c> for a boolean, a number with <c>.</c> as decimal separator, a date as
    ///     <c>YYYY-MM-DD</c>, and one entry per line for a list.
    /// </param>
    /// <returns>The value to store, or <see langword="null"/> for no value.</returns>
    /// <exception cref="DomainValidationException">Thrown when the text does not fit the definition.</exception>
    public JsonElement? ParseText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var trimmed = text.Trim();

        JsonElement value = Type switch
        {
            UserAttributeType.Number => decimal.TryParse(trimmed, NumberStyles.Number | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out var number)
                ? JsonSerializer.SerializeToElement(number)
                : throw Invalid("must be a number"),
            UserAttributeType.Boolean => bool.TryParse(trimmed, out var flag)
                ? JsonSerializer.SerializeToElement(flag)
                : throw Invalid("must be true or false"),
            UserAttributeType.StringList => JsonSerializer.SerializeToElement(
                trimmed.Split('\n').Select(line => line.TrimEnd('\r'))),
            _ => JsonSerializer.SerializeToElement(trimmed)
        };

        return Normalize(value);
    }

    /// <summary>
    ///     Formats a stored value as text for a form, the reverse of <see cref="ParseText(string?)"/>.
    /// </summary>
    /// <param name="value">The stored value, or null.</param>
    /// <returns>The text, or an empty text for no value.</returns>
    public static string FormatText(JsonElement? value)
    {
        return value switch
        {
            null => string.Empty,
            { ValueKind: JsonValueKind.String } text => text.GetString()!,
            { ValueKind: JsonValueKind.True } => "true",
            { ValueKind: JsonValueKind.False } => "false",
            { ValueKind: JsonValueKind.Array } list => string.Join('\n', list.EnumerateArray().Select(entry => entry.ToString())),
            { } other => other.GetRawText()
        };
    }

    /// <summary>
    ///     Reads the entries of a list, trimmed and without the empty ones. Checks the limits of the whole list first,
    ///     so a list that is too long is never matched against the <see cref="Pattern"/>.
    /// </summary>
    private List<string> ReadEntries(JsonElement list)
    {
        var entries = new List<string>();
        var length = 0;

        foreach (var entry in list.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.String)
            {
                throw Invalid("must be a list of texts");
            }

            var text = GetText(entry).Trim();

            if (text.Length == 0)
            {
                continue;
            }

            entries.Add(text);
            length += text.Length;

            if (entries.Count > MaxListEntries)
            {
                throw Invalid($"must not have more than {MaxListEntries} entries");
            }

            if (length > ListMaxLength)
            {
                throw Invalid($"must not be longer than {ListMaxLength} characters in total");
            }
        }

        return entries;
    }

    /// <summary>
    ///     Reads a JSON text. An escaped half of a surrogate pair, e.g. <c>"\ud800"</c>, is valid JSON but no text.
    /// </summary>
    private string GetText(JsonElement value)
    {
        try
        {
            return value.GetString()!;
        }
        catch (InvalidOperationException)
        {
            throw Invalid("contains an invalid character");
        }
    }

    private string? CheckText(string text)
    {
        var trimmed = text.Trim();

        if (trimmed.Length == 0)
        {
            return null;
        }

        // PostgreSQL rejects U+0000 in jsonb, and a claim with control characters is never intended.
        if (trimmed.Any(char.IsControl))
        {
            throw Invalid("must not contain control characters");
        }

        var maxLength = MaxLength ?? ValueMaxLength;

        if (trimmed.Length > maxLength)
        {
            throw Invalid($"must not be longer than {maxLength} characters");
        }

        if (Pattern is not null)
        {
            bool matches;

            try
            {
                matches = Regex.IsMatch(trimmed, WholeValue(Pattern), RegexOptions.CultureInvariant, PatternTimeout);
            }
            catch (RegexMatchTimeoutException)
            {
                throw Invalid(PatternTooSlow);
            }

            if (!matches)
            {
                throw Invalid("does not have the required format");
            }
        }

        return trimmed;
    }

    private const string PatternTooSlow = "could not be checked against its pattern";

    private static string WholeValue(string pattern) => $@"\A(?:{pattern})\z";

    private DomainValidationException Invalid(string problem)
    {
        return new DomainValidationException($"{DisplayName} {problem}.", Name);
    }
}
