// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

namespace Authora.Core.Application.BackchannelLogout;

/// <summary>
///     Settings of OpenID Connect Back-Channel Logout 1.0, bound from the section <see cref="SectionName"/>.
/// </summary>
public sealed class BackchannelLogoutOptions
{
    /// <summary>
    ///     The configuration section of the settings.
    /// </summary>
    public const string SectionName = "Authora:BackchannelLogout";

    /// <summary>
    ///     Delay before the first retry. It doubles with every further failure, up to <see cref="MaxRetryDelay"/>.
    /// </summary>
    public static readonly TimeSpan InitialRetryDelay = TimeSpan.FromSeconds(10);

    /// <summary>
    ///     Longest delay between two attempts.
    /// </summary>
    public static readonly TimeSpan MaxRetryDelay = TimeSpan.FromHours(1);

    /// <summary>
    ///     Whether Back-Channel Logout URIs may use plain HTTP. Defaults to <see langword="false"/>: only HTTPS, because
    ///     the Logout Token identifies the User. Only for development; Authora does not start with it outside the
    ///     environment <c>Development</c>.
    /// </summary>
    public bool AllowHttp { get; set; }

    /// <summary>
    ///     Whether Logout Tokens may be sent to loopback, private, link-local and other non-public addresses, e.g. to
    ///     Clients inside the own network. Defaults to <see langword="false"/>, so whoever manages Clients cannot make
    ///     Authora send requests into its network, e.g. to a cloud metadata service. Checked on the addresses a host name
    ///     resolves to when Authora connects; with a proxy, on the proxy's address. A refused delivery is retried like
    ///     any other failure.
    /// </summary>
    public bool AllowPrivateNetworks { get; set; }

    /// <summary>
    ///     How long a delivery may take before it counts as failed.
    /// </summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    /// <summary>
    ///     How many deliveries of a notification are attempted before Authora gives up.
    /// </summary>
    public const int MaxAttempts = 10;

    /// <summary>
    ///     How long after the Session ended a notification is still delivered; afterwards Authora gives up, even with
    ///     attempts left.
    /// </summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(1);

    /// <summary>
    ///     How often each instance looks for due notifications.
    /// </summary>
    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);

    /// <summary>
    ///     How many notifications an instance sends at the same time.
    /// </summary>
    public const int BatchSize = 20;

    /// <summary>
    ///     How long an instance holds the notifications it claimed. Another instance takes them over afterwards, e.g.
    ///     if the first one stopped while sending.
    /// </summary>
    public static readonly TimeSpan ClaimDuration = Timeout + TimeSpan.FromMinutes(1);

    /// <summary>
    ///     The delay before the next attempt after a failure.
    /// </summary>
    /// <param name="attempts">The number of failed attempts so far, including the one that just failed.</param>
    /// <returns><see cref="InitialRetryDelay"/>, doubled for every earlier failure, at most <see cref="MaxRetryDelay"/>.</returns>
    public static TimeSpan GetRetryDelay(int attempts)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(attempts, 1);

        // 2^12 * 10 seconds is already more than the maximum, so larger exponents are not needed.
        var factor = 1L << Math.Min(attempts - 1, 12);
        var delay = InitialRetryDelay * factor;

        return delay < MaxRetryDelay ? delay : MaxRetryDelay;
    }
}
