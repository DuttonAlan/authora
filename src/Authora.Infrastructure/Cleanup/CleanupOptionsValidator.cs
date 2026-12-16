// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Microsoft.Extensions.Options;

namespace Authora.Infrastructure.Cleanup;

/// <summary>
///     Validates the <see cref="CleanupOptions"/> at startup.
/// </summary>
public sealed class CleanupOptionsValidator : IValidateOptions<CleanupOptions>
{
    /// <inheritdoc/>
    public ValidateOptionsResult Validate(string? name, CleanupOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var failures = new List<string>();
        var section = CleanupOptions.SectionName;

        if (options.Retention < CleanupOptions.MinRetention)
        {
            failures.Add($"'{section}:{nameof(CleanupOptions.Retention)}' must be at least {CleanupOptions.MinRetention}.");
        }

        if (options.AuditRetention < CleanupOptions.MinAuditRetention)
        {
            failures.Add($"'{section}:{nameof(CleanupOptions.AuditRetention)}' must be at least {CleanupOptions.MinAuditRetention}.");
        }

        return failures.Count > 0 ? ValidateOptionsResult.Fail(failures) : ValidateOptionsResult.Success;
    }
}
