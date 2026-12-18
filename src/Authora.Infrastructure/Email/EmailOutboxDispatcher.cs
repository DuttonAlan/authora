// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Abstractions;
using Authora.Core.Application.Email;
using Authora.Core.Domain.Entities;
using Authora.Core.Telemetry;
using Authora.Infrastructure.Persistence;
using Authora.Infrastructure.Persistence.Configurations;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Authora.Infrastructure.Email;

/// <summary>
///     Sends the emails of the <see cref="EmailOutbox"/> that are due, one after another.
/// </summary>
/// <remarks>
///     A batch is claimed for <see cref="ClaimTimeout"/>, so several instances do not send the same email. The emails of a
///     crashed instance are claimed again after that time.
/// </remarks>
/// <param name="context">The DbContext to claim, change and delete the emails.</param>
/// <param name="protector">Decrypts the emails.</param>
/// <param name="emailSender">Sends the emails.</param>
/// <param name="metrics">Counts expired emails.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="logger">The Logger to record failed and expired emails.</param>
public sealed class EmailOutboxDispatcher(
    AuthoraContext context,
    IEmailMessageProtector protector,
    IEmailSender emailSender,
    AuthoraMetrics metrics,
    TimeProvider timeProvider,
    ILogger<EmailOutboxDispatcher> logger)
{
    /// <summary>
    ///     How many emails are claimed at once.
    /// </summary>
    public const int BatchSize = 10;

    /// <summary>
    ///     How long a batch is claimed.
    /// </summary>
    public static readonly TimeSpan ClaimTimeout = TimeSpan.FromMinutes(2);

    /// <summary>
    ///     The wait after the first failed attempt. It doubles with every further one, up to <see cref="MaxRetryDelay"/>.
    /// </summary>
    public static readonly TimeSpan FirstRetryDelay = TimeSpan.FromSeconds(30);

    /// <summary>
    ///     The longest wait between two attempts.
    /// </summary>
    public static readonly TimeSpan MaxRetryDelay = TimeSpan.FromMinutes(15);

    // An email is only started while the claim lasts twice as long as sending may take.
    private static readonly TimeSpan MinClaimLeft = 2 * EmailOptions.Timeout;

    /// <summary>
    ///     Claims a batch of due emails and sends them.
    /// </summary>
    /// <param name="stoppingToken">When cancelled, the email in progress is still sent, the others are left for later.</param>
    /// <param name="abortToken">When cancelled, the email in progress is given up, too.</param>
    /// <returns>How many emails were claimed. Zero if none is due.</returns>
    public async Task<int> DeliverBatchAsync(CancellationToken stoppingToken, CancellationToken abortToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var claimedUntil = now + ClaimTimeout;

        var claimed = await context.OutboxEmails
            .FromSqlRaw(OutboxEmailConfiguration.ClaimSql, claimedUntil, now, BatchSize)
            .AsNoTracking()
            .ToListAsync(stoppingToken);
        var emails = claimed.OrderBy(email => email.NextAttemptAt).ThenBy(email => email.Id).ToList();

        for (var index = 0; index < emails.Count; index++)
        {
            if (stoppingToken.IsCancellationRequested
                || timeProvider.GetUtcNow().UtcDateTime + MinClaimLeft > claimedUntil
                || !await DeliverAsync(emails[index], abortToken))
            {
                await ReleaseAsync(emails[index..]);

                break;
            }
        }

        return emails.Count;
    }

    private static TimeSpan RetryDelay(int attempts)
    {
        // The exponent is capped, so it cannot overflow.
        var delay = FirstRetryDelay * Math.Pow(2, Math.Clamp(attempts - 1, 0, 10));

        return delay < MaxRetryDelay ? delay : MaxRetryDelay;
    }

    // Returns false if sending was aborted, so the email is still claimed.
    private async Task<bool> DeliverAsync(OutboxEmail email, CancellationToken abortToken)
    {
        if (email.ExpiresAt <= timeProvider.GetUtcNow().UtcDateTime)
        {
            await ExpireAsync(email, email.Attempts - 1);

            return true;
        }

        if (protector.Unprotect(email.ProtectedMessage) is not { } message)
        {
            await RetryLaterAsync(email, "it cannot be decrypted with the Data Protection keys");

            return true;
        }

        try
        {
            await emailSender.SendAsync(message, abortToken);
        }
        catch (OperationCanceledException) when (abortToken.IsCancellationRequested)
        {
            return false;
        }
        catch (EmailDeliveryException exception)
        {
            await RetryLaterAsync(email, exception.Message);

            return true;
        }
        catch (Exception exception) when (!abortToken.IsCancellationRequested)
        {
            // Only the type: the message could quote the address.
            await RetryLaterAsync(email, $"unexpected {exception.GetType().Name}");

            return true;
        }

        // Without a token from here on: an email that was sent must not be sent again.
        await Claimed(email).ExecuteDeleteAsync(CancellationToken.None);

        return true;
    }

    private async Task RetryLaterAsync(OutboxEmail email, string reason)
    {
        var nextAttemptAt = timeProvider.GetUtcNow().UtcDateTime + RetryDelay(email.Attempts);

        if (nextAttemptAt >= email.ExpiresAt)
        {
            // The next attempt would be too late: the code or link no longer works then.
            await ExpireAsync(email, email.Attempts);

            return;
        }

        await Claimed(email).ExecuteUpdateAsync(
            setters => setters
                .SetProperty(row => row.NextAttemptAt, nextAttemptAt)
                .SetProperty(row => row.ClaimedUntil, (DateTime?)null),
            CancellationToken.None);

        logger.QueuedEmailFailed(email.Id, email.Purpose, nextAttemptAt, reason);
    }

    private async Task ExpireAsync(OutboxEmail email, int attempts)
    {
        // Zero if another instance took over the email after the claim timed out.
        if (await Claimed(email).ExecuteDeleteAsync(CancellationToken.None) == 0)
        {
            return;
        }

        metrics.EmailExpired(email.Purpose);
        logger.QueuedEmailExpired(email.Id, email.Purpose, attempts, email.ExpiresAt);
    }

    // Gives back emails that were claimed but not tried, so another instance or the next start sends them at once.
    private async Task ReleaseAsync(IReadOnlyList<OutboxEmail> emails)
    {
        foreach (var email in emails)
        {
            await Claimed(email).ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(row => row.Attempts, row => row.Attempts - 1)
                    .SetProperty(row => row.ClaimedUntil, (DateTime?)null),
                CancellationToken.None);
        }
    }

    private IQueryable<OutboxEmail> Claimed(OutboxEmail email)
    {
        return context.OutboxEmails.Where(row => row.Id == email.Id && row.Attempts == email.Attempts);
    }
}
