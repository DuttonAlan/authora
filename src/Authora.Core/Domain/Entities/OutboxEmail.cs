// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

namespace Authora.Core.Domain.Entities;

/// <summary>
///     Represents an email that waits for delivery. Deleted once it is sent or expired.
/// </summary>
public sealed class OutboxEmail
{
    private OutboxEmail()
    {
    }

    /// <summary>
    ///     Unique identifier.
    /// </summary>
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    /// <summary>
    ///     Date and time of creation in UTC.
    /// </summary>
    public DateTime CreatedAt { get; private set; }

    /// <summary>
    ///     Date and time in UTC after which the email is useless and no longer sent.
    /// </summary>
    public DateTime ExpiresAt { get; private set; }

    /// <summary>
    ///     Date and time in UTC from which on the email is sent.
    /// </summary>
    public DateTime NextAttemptAt { get; private set; }

    /// <summary>
    ///     How often an instance claimed the email to send it. Together with the Id, it identifies a claim: an instance
    ///     whose claim timed out no longer changes the row.
    /// </summary>
    public int Attempts { get; private set; }

    /// <summary>
    ///     Date and time in UTC until which an instance is sending the email, or null. After that time the instance is
    ///     considered crashed, and another one sends the email.
    /// </summary>
    public DateTime? ClaimedUntil { get; private set; }

    /// <summary>
    ///     What the email is for, for logs and metrics.
    /// </summary>
    public string Purpose { get; private set; } = null!;

    /// <summary>
    ///     The encrypted email. It contains the address and one-time codes and links, so it is never stored in plain text.
    /// </summary>
    public string ProtectedMessage { get; private set; } = null!;

    /// <summary>
    ///     Creates an email that is due at once.
    /// </summary>
    /// <param name="purpose">What the email is for.</param>
    /// <param name="protectedMessage">The encrypted email.</param>
    /// <param name="now">The current time in UTC.</param>
    /// <param name="lifetime">After which time the email is useless.</param>
    /// <returns>The email.</returns>
    public static OutboxEmail Create(string purpose, string protectedMessage, DateTime now, TimeSpan lifetime)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(purpose);
        ArgumentException.ThrowIfNullOrWhiteSpace(protectedMessage);
        UtcGuard.EnsureUtc(now);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(lifetime, TimeSpan.Zero);

        return new OutboxEmail
        {
            Purpose = purpose,
            ProtectedMessage = protectedMessage,
            CreatedAt = now,
            ExpiresAt = now + lifetime,
            NextAttemptAt = now
        };
    }
}
