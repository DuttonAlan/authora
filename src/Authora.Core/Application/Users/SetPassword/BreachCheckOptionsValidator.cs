// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Microsoft.Extensions.Options;

namespace Authora.Core.Application.Users.SetPassword;

/// <summary>
///     Validates the <see cref="BreachCheckOptions"/> at startup.
/// </summary>
public sealed class BreachCheckOptionsValidator : IValidateOptions<BreachCheckOptions>
{
    /// <inheritdoc/>
    public ValidateOptionsResult Validate(string? name, BreachCheckOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var failures = new List<string>();
        var section = BreachCheckOptions.SectionName;

        // The hash prefix is appended to the path, which a query or fragment would swallow.
        if (!Uri.TryCreate(options.Endpoint, UriKind.Absolute, out var endpoint)
            || endpoint.Scheme != Uri.UriSchemeHttps
            || endpoint.UserInfo.Length > 0
            || options.Endpoint.Contains('?', StringComparison.Ordinal)
            || options.Endpoint.Contains('#', StringComparison.Ordinal))
        {
            failures.Add($"'{section}:{nameof(BreachCheckOptions.Endpoint)}' must be an absolute HTTPS URL without credentials, query and fragment.");
        }

        if (options.Timeout < BreachCheckOptions.MinTimeout || options.Timeout > BreachCheckOptions.MaxTimeout)
        {
            failures.Add($"'{section}:{nameof(BreachCheckOptions.Timeout)}' must be between {BreachCheckOptions.MinTimeout} and {BreachCheckOptions.MaxTimeout}.");
        }

        // Padding entries have the count 0, so 0 would refuse passwords at random.
        if (options.MinimumBreachCount is < 1 or > BreachCheckOptions.MaxMinimumBreachCount)
        {
            failures.Add($"'{section}:{nameof(BreachCheckOptions.MinimumBreachCount)}' must be between 1 and {BreachCheckOptions.MaxMinimumBreachCount}.");
        }

        return failures.Count > 0 ? ValidateOptionsResult.Fail(failures) : ValidateOptionsResult.Success;
    }
}
