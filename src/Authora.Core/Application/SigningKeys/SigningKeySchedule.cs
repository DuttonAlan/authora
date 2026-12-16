// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Domain.Entities;

namespace Authora.Core.Application.SigningKeys;

/// <summary>
///     Derives the states of the signing keys Authora manages from their timestamps. Shared by the maintenance, the
///     admin API, the provider of the keys and the health check, so they all agree on which key signs.
/// </summary>
public static class SigningKeySchedule
{
    /// <summary>
    ///     How long a key signs before the next one takes over.
    /// </summary>
    public static readonly TimeSpan RotationInterval = TimeSpan.FromDays(90);

    /// <summary>
    ///     How long a new key is published before it signs, so every Client that caches the JWKS
    ///     knows it before the first token signed with it arrives.
    /// </summary>
    public static readonly TimeSpan PublishLead = TimeSpan.FromDays(2);

    /// <summary>
    ///     How long a key stays published after it stopped signing, so the tokens it signed can still be validated:
    ///     longer than the longest lifetime of a signed token plus the hour Clients may cache the JWKS.
    /// </summary>
    public static readonly TimeSpan RetainFor = TimeSpan.FromDays(2);

    /// <summary>
    ///     How often every instance maintains the signing keys and reads them again.
    /// </summary>
    public static readonly TimeSpan MaintenanceInterval = TimeSpan.FromMinutes(1);

    /// <summary>
    ///     The key that signs at a point in time: of the published keys whose activation has passed, the one that
    ///     activated last.
    /// </summary>
    /// <param name="keys">The keys.</param>
    /// <param name="now">The point in time (UTC).</param>
    /// <returns>The active key, or <see langword="null"/> if there is none.</returns>
    public static ManagedSigningKey? GetActive(IEnumerable<ManagedSigningKey> keys, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(keys);

        return keys
            .Where(key => key.HasActivated(now))
            .OrderByDescending(key => key.ActivatesAt)
            .ThenByDescending(key => key.CreatedAt)
            .FirstOrDefault();
    }

    /// <summary>
    ///     The published key that activates next.
    /// </summary>
    /// <param name="keys">The keys.</param>
    /// <param name="now">The point in time (UTC).</param>
    /// <returns>The next key, or <see langword="null"/> if there is none.</returns>
    public static ManagedSigningKey? GetNext(IEnumerable<ManagedSigningKey> keys, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(keys);

        return keys
            .Where(key => key.IsPublished && key.ActivatesAt > now)
            .OrderBy(key => key.ActivatesAt)
            .FirstOrDefault();
    }

    /// <summary>
    ///     When the active key is due to be replaced.
    /// </summary>
    /// <param name="active">The active key.</param>
    /// <returns>The point in time (UTC).</returns>
    public static DateTime GetRotationDue(ManagedSigningKey active)
    {
        ArgumentNullException.ThrowIfNull(active);

        return active.ActivatesAt + RotationInterval;
    }

    /// <summary>
    ///     The state of a key at a point in time.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="active">The active key, see <see cref="GetActive"/>.</param>
    /// <param name="now">The point in time (UTC).</param>
    /// <returns>The state.</returns>
    public static SigningKeyState GetState(ManagedSigningKey key, ManagedSigningKey? active, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(key);

        if (key.RevokedAt is not null)
        {
            return SigningKeyState.Revoked;
        }

        if (!key.IsPublished)
        {
            return SigningKeyState.Removed;
        }

        if (key.ActivatesAt > now)
        {
            return SigningKeyState.Next;
        }

        return key == active ? SigningKeyState.Active : SigningKeyState.Retired;
    }
}
