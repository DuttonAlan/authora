// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Abstractions;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Authora.Infrastructure.Email;

/// <summary>
///     Runs the <see cref="EmailOutboxDispatcher"/> whenever this instance queued an email and every
///     <see cref="PollInterval"/>, for retries and the emails other instances left behind.
/// </summary>
/// <remarks>
///     When the server stops, only the email in progress is finished, until the shutdown timeout of the host
///     (<c>HostOptions.ShutdownTimeout</c>) passes. Everything else stays in the database and is sent by another instance
///     or after the next start. Disposing the service without a completed <see cref="StopAsync"/> gives up at once.
/// </remarks>
/// <param name="signal">Tells when this instance queued an email.</param>
/// <param name="scopeFactory">Creates a scope with its own DbContext per batch.</param>
/// <param name="emailSender">Tells whether email delivery is configured.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="logger">The Logger to record failed runs.</param>
public sealed class BackgroundEmailDeliveryService(
    EmailOutboxSignal signal,
    IServiceScopeFactory scopeFactory,
    IEmailSender emailSender,
    TimeProvider timeProvider,
    ILogger<BackgroundEmailDeliveryService> logger) : BackgroundService
{
    /// <summary>
    ///     How often the database is checked for due emails.
    /// </summary>
    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);

    // Cancelled when the shutdown timeout passes, not when stopping starts, so the email in progress is finished.
    private readonly CancellationTokenSource _abort = new();

    private int _disposed;

    // Whether the last run failed, so an unavailable database is logged once and not with every poll.
    private bool _failing;

    /// <inheritdoc/>
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        // Waits until the email in progress is sent or the shutdown timeout passed.
        await base.StopAsync(cancellationToken);

        if (ExecuteTask is { IsCompleted: false })
        {
            await _abort.CancelAsync();
        }
    }

    /// <inheritdoc/>
    public override void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        // Not disposed: the host may dispose the service while CancelAsync in StopAsync is still running, and disposing
        // the source then drops the cancellation. Without a timer or wait handle, it holds nothing to release.
        _abort.Cancel();
        base.Dispose();
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(PollInterval, timeProvider);

        try
        {
            var tick = timer.WaitForNextTickAsync(stoppingToken).AsTask();
            var wake = signal.WaitAsync(stoppingToken);

            while (!stoppingToken.IsCancellationRequested)
            {
                await DeliverAsync(stoppingToken);
                await await Task.WhenAny(tick, wake);

                // Only replaced once completed: the timer allows a single waiter, and a signal must not be lost.
                if (tick.IsCompleted)
                {
                    tick = timer.WaitForNextTickAsync(stoppingToken).AsTask();
                }

                if (wake.IsCompleted)
                {
                    wake = signal.WaitAsync(stoppingToken);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested || _abort.IsCancellationRequested)
        {
            // The server stops.
        }
    }

    private async Task DeliverAsync(CancellationToken stoppingToken)
    {
        // Emails stored before email delivery was turned off wait until it is turned on again or they expire.
        if (!emailSender.IsEnabled)
        {
            return;
        }

        try
        {
            int claimed;

            do
            {
                await using var scope = scopeFactory.CreateAsyncScope();

                claimed = await scope.ServiceProvider.GetRequiredService<EmailOutboxDispatcher>()
                    .DeliverBatchAsync(stoppingToken, _abort.Token);
            }
            while (claimed > 0 && !stoppingToken.IsCancellationRequested && !_abort.IsCancellationRequested);

            _failing = false;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // E.g. the database is unavailable. Must not stop the host; the next poll tries again.
            if (!_failing && !_abort.IsCancellationRequested)
            {
                logger.EmailOutboxFailed(exception);
            }

            _failing = true;
        }
    }
}
