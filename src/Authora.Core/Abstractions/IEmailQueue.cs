// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Application.Email;

namespace Authora.Core.Abstractions;

/// <summary>
///     Sends emails in the background through <see cref="IEmailSender"/>, so a request does not wait for the mail
///     server. The emails are stored encrypted in the database until they are sent or expire.
/// </summary>
/// <remarks>
///     An email joins the transaction of the caller, if there is one, so it is sent only if the change is committed. A
///     failed email is tried again until it expires. In rare cases, e.g. when an instance crashes right after the mail
///     server accepted an email, it is sent twice.
/// </remarks>
public interface IEmailQueue
{
    /// <summary>
    ///     How long a notice without a code or link is tried: long enough to outlast a mail server that fails over a
    ///     weekend, because it may be the only sign that someone else changed the account.
    /// </summary>
    public static readonly TimeSpan NoticeLifetime = TimeSpan.FromDays(3);

    /// <summary>
    ///     Queues an email for delivery.
    /// </summary>
    /// <param name="message">The email to send.</param>
    /// <param name="lifetime">
    ///     After which time the email is useless and no longer sent: the lifetime of the code or link in it, or
    ///     <see cref="NoticeLifetime"/>.
    /// </param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns><see langword="true"/> if the email was queued, <see langword="false"/> if the queue is full.</returns>
    public Task<bool> TryEnqueueAsync(EmailMessage message, TimeSpan lifetime, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Does the same work as <see cref="TryEnqueueAsync"/>, but discards the email. For a caller whose response time
    ///     must not reveal whether an email is sent, e.g. whether an account exists for an address.
    /// </summary>
    /// <param name="message">An email like the one that would be sent.</param>
    /// <param name="lifetime">The lifetime of the email.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>A Task that completes once the email is discarded.</returns>
    public Task EnqueueAndDiscardAsync(EmailMessage message, TimeSpan lifetime, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Counts the emails that wait for delivery.
    /// </summary>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>The number of emails.</returns>
    public Task<long> CountPending(CancellationToken cancellationToken = default);

    /// <summary>
    ///     Tells when the oldest email that still waits for delivery was queued.
    /// </summary>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>Date and time in UTC, or null if no email waits.</returns>
    public Task<DateTime?> GetOldestPendingCreatedAt(CancellationToken cancellationToken = default);
}
