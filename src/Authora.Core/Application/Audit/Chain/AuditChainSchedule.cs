// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

namespace Authora.Core.Application.Audit.Chain;

/// <summary>
///     When and in which portions the hash chain of the audit log is sealed.
/// </summary>
public static class AuditChainSchedule
{
    /// <summary>
    ///     How often new events are sealed into the chain. Until then, an event can be changed without a trace.
    /// </summary>
    public static readonly TimeSpan SealInterval = TimeSpan.FromSeconds(5);

    /// <summary>
    ///     How far back the sealing looks for events that were committed late, e.g. by a long transaction or an
    ///     instance with a clock that is behind. Older events that are not sealed yet are reported by the verification.
    /// </summary>
    public static readonly TimeSpan LateEventWindow = TimeSpan.FromHours(1);

    /// <summary>
    ///     How many events are sealed or verified per batch.
    /// </summary>
    public const int BatchSize = 1000;
}
