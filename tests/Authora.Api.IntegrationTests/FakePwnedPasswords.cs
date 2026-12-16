// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace Authora.Api.IntegrationTests;

/// <summary>
///     A fake of the range API of <i>Pwned Passwords</i>. Every response has entries of other passwords and padding
///     entries with the count 0, like the real one with <c>Add-Padding</c>.
/// </summary>
public sealed class FakePwnedPasswords : HttpMessageHandler
{
    private readonly ConcurrentQueue<HttpRequestMessage> _requests = new();

    private readonly ConcurrentDictionary<string, string> _entries = new(StringComparer.Ordinal);

    private readonly ConcurrentDictionary<string, Func<CancellationToken, Task<HttpResponseMessage>>> _responses = new(StringComparer.Ordinal);

    /// <summary>
    ///     The requests received that could be about a password.
    /// </summary>
    /// <param name="password">The password.</param>
    /// <returns>The requests with the prefix of its hash.</returns>
    public IReadOnlyList<HttpRequestMessage> RequestsFor(string password)
        => [.. _requests.Where(request => request.RequestUri!.Segments[^1] == Hash(password)[..5])];

    /// <summary>
    ///     The number of requests for the range that is only requested at startup, to check that the service answers.
    /// </summary>
    public int Probes => _requests.Count(IsProbe);

    /// <summary>
    ///     Answers these requests with something else than a range, or null.
    /// </summary>
    public Func<HttpResponseMessage>? ProbeResponse { get; set; }

    /// <summary>
    ///     Adds a password to the known ones.
    /// </summary>
    /// <param name="password">The password.</param>
    /// <param name="count">How often it was seen; 0 for a padding entry.</param>
    public void Add(string password, long count) => _entries[Hash(password)[..5]] = $"{Hash(password)[5..]}:{count}";

    /// <summary>
    ///     Answers the requests about a password with something else than its range.
    /// </summary>
    /// <param name="password">The password.</param>
    /// <param name="response">Creates the response.</param>
    public void Respond(string password, Func<CancellationToken, Task<HttpResponseMessage>> response) => _responses[Hash(password)[..5]] = response;

    /// <summary>
    ///     The SHA-1 hash of a password in upper case hex.
    /// </summary>
    /// <param name="password">The password.</param>
    /// <returns>The hash.</returns>
#pragma warning disable CA5350 // The range API is keyed by SHA-1.
    public static string Hash(string password) => Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(password)));
#pragma warning restore CA5350

    private static bool IsProbe(HttpRequestMessage request) => request.RequestUri!.Segments[^1] == "00000";

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        cancellationToken.ThrowIfCancellationRequested();
        _requests.Enqueue(request);

        if (ProbeResponse is { } probeResponse && IsProbe(request))
        {
            return probeResponse();
        }

        var prefix = request.RequestUri!.Segments[^1];

        if (_responses.TryGetValue(prefix, out var response))
        {
            return await response(cancellationToken);
        }

        string[] lines = [$"{new string('0', 35)}:12", _entries.GetValueOrDefault(prefix, $"{new string('1', 35)}:3"), $"{new string('F', 35)}:0"];

        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(string.Join("\r\n", lines)) };
    }
}
