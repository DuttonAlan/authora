// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Application.SigningKeys;
using Authora.Infrastructure.Security;

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Authora.Infrastructure.HealthChecks;

/// <summary>
///     Checks the signing keys Authora manages itself: <see cref="HealthStatus.Unhealthy"/> if this instance has no
///     active key it can decrypt, so it cannot sign tokens; <see cref="HealthStatus.Degraded"/> if the rotation is
///     stuck (no next key although the rotation is due within <see cref="SigningKeySchedule.PublishLead"/>), or the
///     last maintenance or load failed.
/// </summary>
/// <param name="provider">The provider of the keys.</param>
/// <param name="timeProvider">The clock.</param>
public sealed class AutomaticSigningKeysHealthCheck(
    DatabaseSigningKeyProvider provider,
    TimeProvider timeProvider) : IHealthCheck
{
    /// <inheritdoc/>
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var current = provider.Current;

        if (current.ActiveKeyId is null)
        {
            return Task.FromResult(HealthCheckResult.Unhealthy("No signing key is loaded, so tokens cannot be signed."));
        }

        if (current.ActiveKeyUnreadable)
        {
            return Task.FromResult(HealthCheckResult.Unhealthy(
                $"The active signing key {current.ActiveKeyId} cannot be decrypted with the Data Protection keys of this instance, so tokens cannot be signed."));
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var rotationDue = current.ActiveSince!.Value + SigningKeySchedule.RotationInterval;

        // The maintenance creates the next key once the rotation is due within the lead; two runs of grace.
        var nextKeyExpectedBy = rotationDue - SigningKeySchedule.PublishLead + (2 * SigningKeySchedule.MaintenanceInterval);

        if (!current.HasNextKey && now >= nextKeyExpectedBy)
        {
            return Task.FromResult(HealthCheckResult.Degraded(
                $"The rotation of signing key {current.ActiveKeyId} is due at {rotationDue:O}, but no next key is published yet."));
        }

        if (provider.MaintenanceFailure is { } maintenanceFailure)
        {
            return Task.FromResult(HealthCheckResult.Degraded($"The last maintenance of the signing keys failed: {maintenanceFailure}"));
        }

        if (current.LoadFailure is { } loadFailure)
        {
            return Task.FromResult(HealthCheckResult.Degraded($"The signing keys could not be loaded, the previous keys stay in use: {loadFailure}"));
        }

        return Task.FromResult(HealthCheckResult.Healthy(
            $"Tokens are signed with key {current.ActiveKeyId}, due for rotation at {rotationDue:O}."));
    }
}
