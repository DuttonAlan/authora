// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Abstractions;
using Authora.Core.Application.Email;
using Authora.Core.Domain.Entities;
using Authora.Infrastructure.Persistence;
using Authora.Infrastructure.Persistence.Configurations;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Authora.Infrastructure.Email;

/// <summary>
///     Stores emails in the database until <see cref="BackgroundEmailDeliveryService"/> of any instance sends them.
/// </summary>
/// <param name="context">The DbContext of the request, whose transaction the emails join.</param>
/// <param name="protector">Encrypts the emails.</param>
/// <param name="signal">Wakes the delivery of this instance.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="logger">The Logger to record a full outbox.</param>
public sealed class EmailOutbox(
    AuthoraContext context,
    IEmailMessageProtector protector,
    EmailOutboxSignal signal,
    TimeProvider timeProvider,
    ILogger<EmailOutbox> logger) : IEmailQueue
{
    /// <summary>
    ///     How many emails wait at most. Further emails are refused until the delivery catches up.
    /// </summary>
    public const int Capacity = 10_000;

    private const string Savepoint = "email_outbox";

    /// <inheritdoc/>
    public async Task<bool> TryEnqueueAsync(EmailMessage message, TimeSpan lifetime, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (await InsertAsync(message, lifetime, keep: true, cancellationToken))
        {
            return true;
        }

        logger.EmailOutboxFull(Capacity, message.Purpose);

        return false;
    }

    /// <inheritdoc/>
    public Task EnqueueAndDiscardAsync(EmailMessage message, TimeSpan lifetime, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        return InsertAsync(message, lifetime, keep: false, cancellationToken);
    }

    /// <inheritdoc/>
    public Task<long> CountPending(CancellationToken cancellationToken = default)
    {
        return context.OutboxEmails.LongCountAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public Task<DateTime?> GetOldestPendingCreatedAt(CancellationToken cancellationToken = default)
    {
        return context.OutboxEmails.MinAsync(email => (DateTime?)email.CreatedAt, cancellationToken);
    }

    // A kept and a discarded email take the same round trips: savepoint, insert, and releasing the savepoint or rolling
    // back to it.
    private async Task<bool> InsertAsync(EmailMessage message, TimeSpan lifetime, bool keep, CancellationToken cancellationToken)
    {
        var email = OutboxEmail.Create(message.Purpose, protector.Protect(message), timeProvider.GetUtcNow().UtcDateTime, lifetime);

        await using var transaction = await context.BeginOrJoinTransactionAsync(cancellationToken);
        var current = context.Database.CurrentTransaction!;

        await current.CreateSavepointAsync(Savepoint, cancellationToken);

        var inserted = await context.Database.ExecuteSqlRawAsync(
            OutboxEmailConfiguration.InsertSql,
            [email.Id, email.CreatedAt, email.ExpiresAt, email.NextAttemptAt, email.Purpose, email.ProtectedMessage, Capacity],
            cancellationToken) == 1;

        if (keep)
        {
            await current.ReleaseSavepointAsync(Savepoint, cancellationToken);
            signal.WakeAfterCommit(context);
        }
        else
        {
            await current.RollbackToSavepointAsync(Savepoint, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);

        return inserted;
    }
}
