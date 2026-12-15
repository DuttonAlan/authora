// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

using Authora.Core.Abstractions;
using Authora.Core.Application.Users.SetPassword;
using Authora.Core.Telemetry;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Authora.Infrastructure.Security;

/// <summary>
///     Looks passwords up in the range API of Have I Been Pwned <i>Pwned Passwords</i>, or a mirror of it, with
///     k-anonymity: only the first five hex characters of the SHA-1 hash are sent. The service answers with the rest of
///     every known hash that starts with them, and the comparison happens here.
/// </summary>
/// <remarks>
///     Fails open: if the service is slow, unreachable or answers with something else, the password is accepted and a
///     warning is logged, so an outage of another service does not stop Users from changing a password. The length and
///     the common passwords are still checked by the <see cref="PasswordPolicy"/>.
/// </remarks>
/// <param name="httpClientFactory">Creates the HTTP client <see cref="HttpClientName"/>.</param>
/// <param name="options">The settings of the check.</param>
/// <param name="metrics">Counts the checks.</param>
/// <param name="logger">The Logger to record failed checks.</param>
public sealed class PwnedPasswordsChecker(
    IHttpClientFactory httpClientFactory,
    IOptions<BreachCheckOptions> options,
    AuthoraMetrics metrics,
    ILogger<PwnedPasswordsChecker> logger) : IBreachedPasswordChecker
{
    /// <summary>
    ///     Name of the HTTP client.
    /// </summary>
    public const string HttpClientName = "Authora.PwnedPasswords";

    /// <summary>
    ///     Largest response accepted; a padded range is about 40 kilobytes.
    /// </summary>
    public const int MaxResponseLength = 1024 * 1024;

    private const int PrefixLength = 5;

    private const int SuffixLength = (SHA1.HashSizeInBytes * 2) - PrefixLength;

    /// <inheritdoc/>
    public async Task<bool> IsBreachedAsync(string password, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(password);

        if (!options.Value.Enabled)
        {
            return false;
        }

        var hash = Hash(password);
        var (count, failure) = await GetBreachCountAsync(hash[..PrefixLength], hash[PrefixLength..], cancellationToken);

        if (failure is not null)
        {
            metrics.PasswordBreachCheck(AuthoraMetrics.PasswordBreachCheckResults.Failed);
            logger.PasswordBreachCheckFailed(failure);

            return false;
        }

        var breached = count >= options.Value.MinimumBreachCount;

        metrics.PasswordBreachCheck(breached
            ? AuthoraMetrics.PasswordBreachCheckResults.Breached
            : AuthoraMetrics.PasswordBreachCheckResults.NotBreached);

        return breached;
    }

    /// <summary>
    ///     Requests one fixed range, which belongs to no password, to check that the service answers as expected.
    /// </summary>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>Why the service cannot be used, or null if it answered with a list of hashes.</returns>
    internal async Task<string?> ProbeAsync(CancellationToken cancellationToken = default)
        => (await GetBreachCountAsync(new string('0', PrefixLength), new string('0', SuffixLength), cancellationToken)).Failure;

    [SuppressMessage("Security", "CA5350:Do Not Use Weak Cryptographic Algorithms", Justification = "The range API is keyed by SHA-1. The hash is only used for the lookup and never stored.")]
    private static string Hash(string password) => Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(password)));

    private async Task<(long Count, string? Failure)> GetBreachCountAsync(string prefix, string suffix, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri($"{options.Value.Endpoint.TrimEnd('/')}/{prefix}"));

        // Entries with the count 0 fill the response up, so its size does not tell an observer the prefix.
        request.Headers.Add("Add-Padding", "true");
        request.Headers.UserAgent.ParseAdd("Authora");

        using var http = httpClientFactory.CreateClient(HttpClientName);

        try
        {
            // Reads the whole body before it returns, so the timeout and the size limit of the client cover it too.
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                return (0, $"HTTP {(int)response.StatusCode}");
            }

            return FindCount(Encoding.UTF8.GetString(await response.Content.ReadAsByteArrayAsync(cancellationToken)), suffix);
        }
        catch (HttpRequestException exception)
        {
            return (0, exception.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return (0, $"No response within {options.Value.Timeout}");
        }
    }

    /// <summary>
    ///     Finds a hash in a response with lines of the form <c>SUFFIX:COUNT</c>.
    /// </summary>
    private static (long Count, string? Failure) FindCount(string body, string suffix)
    {
        var found = 0L;
        var hasEntries = false;

        foreach (var rawLine in body.AsSpan().EnumerateLines())
        {
            var line = rawLine.Trim();

            if (line.IsEmpty)
            {
                continue;
            }

            // Anything else, e.g. the HTML page of a proxy, must not pass for "not breached".
            if (line.Length <= SuffixLength + 1
                || line[SuffixLength] != ':'
                || !long.TryParse(line[(SuffixLength + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var count))
            {
                return (0, "The response is not a list of hashes");
            }

            hasEntries = true;

            if (line[..SuffixLength].Equals(suffix, StringComparison.OrdinalIgnoreCase))
            {
                found = Math.Max(found, count);
            }
        }

        // Every range of the service has entries, so an empty one means that something is broken.
        return hasEntries ? (found, null) : (0, "The response is empty");
    }
}
