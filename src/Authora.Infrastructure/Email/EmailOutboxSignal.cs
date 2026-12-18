// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.Data.Common;
using System.Runtime.CompilerServices;
using System.Threading.Channels;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Authora.Infrastructure.Email;

/// <summary>
///     Wakes the email delivery of this instance once the transaction that queued an email is committed, so the email
///     does not wait for the next poll. Before the commit, the delivery would not see the email yet.
/// </summary>
public sealed class EmailOutboxSignal : DbTransactionInterceptor
{
    private readonly ConditionalWeakTable<DbContext, object> _waitingForCommit = [];

    // One pending signal is enough: the delivery then reads everything that is due.
    private readonly Channel<bool> _channel = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    /// <inheritdoc/>
    public override void TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData)
    {
        ArgumentNullException.ThrowIfNull(eventData);

        Wake(eventData.Context);
    }

    /// <inheritdoc/>
    public override Task TransactionCommittedAsync(
        DbTransaction transaction,
        TransactionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);

        Wake(eventData.Context);

        return Task.CompletedTask;
    }

    /// <summary>
    ///     Wakes the delivery when the current transaction of a DbContext is committed.
    /// </summary>
    /// <param name="context">The DbContext that stored an email.</param>
    internal void WakeAfterCommit(DbContext context) => _waitingForCommit.AddOrUpdate(context, context);

    /// <summary>
    ///     Waits until an email was queued since the last call.
    /// </summary>
    /// <param name="cancellationToken">CancellationToken to stop waiting.</param>
    /// <returns>A Task that completes once there is an email.</returns>
    internal Task WaitAsync(CancellationToken cancellationToken) => _channel.Reader.ReadAsync(cancellationToken).AsTask();

    private void Wake(DbContext? context)
    {
        if (context is not null && _waitingForCommit.Remove(context))
        {
            _channel.Writer.TryWrite(true);
        }
    }
}
