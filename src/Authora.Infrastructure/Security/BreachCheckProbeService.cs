// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Application.Users.SetPassword;

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Authora.Infrastructure.Security;

/// <summary>
///     Checks once at startup that the service with the known breached passwords answers, if the check is on.
/// </summary>
/// <remarks>
///     The check of a password fails open, so a firewall that blocks <see cref="BreachCheckOptions.Endpoint"/>
///     would turn it off almost unnoticed. A failure is only logged: an outage of another service must not stop Authora from starting.
/// </remarks>
/// <param name="checker">Requests a range from the service.</param>
/// <param name="options">The settings of the check.</param>
/// <param name="logger">The Logger to record that the service cannot be used.</param>
public sealed class BreachCheckProbeService(
    PwnedPasswordsChecker checker,
    IOptions<BreachCheckOptions> options,
    ILogger<BreachCheckProbeService> logger) : BackgroundService
{
    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            return;
        }

        string? failure;

        try
        {
            failure = await checker.ProbeAsync(stoppingToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // An unhandled exception of a background service would stop the host.
            failure = exception.Message;
        }

        if (failure is not null)
        {
            logger.PasswordBreachCheckUnavailable(BreachCheckOptions.Endpoint, failure);
        }
    }
}
