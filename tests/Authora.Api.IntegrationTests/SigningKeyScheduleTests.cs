// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Api.Controllers;
using Authora.Api.Security;
using Authora.Core.Application.BackchannelLogout;
using Authora.Core.Application.Oidc;
using Authora.Core.Application.SigningKeys;
using Authora.Core.Domain.Entities;

using Microsoft.Extensions.Configuration;

namespace Authora.Api.IntegrationTests;

/// <summary>
///     Checks that the schedule of the signing keys fits the lifetimes of the tokens and the caching of the JWKS, and
///     that the Data Protection keys they are encrypted with must be configured. Needs no database.
/// </summary>
public sealed class SigningKeyScheduleTests
{
    private static readonly TimeSpan JwksCacheDuration = TimeSpan.FromSeconds(OidcController.MetadataCacheDurationSeconds);

    [Fact]
    public void RetainFor_CoversTheLongestTokenPlusTheJwksCache()
    {
        TimeSpan[] lifetimes = [IdTokenIssuer.Lifetime, TimeSpan.FromSeconds(Client.MaxAccessTokenTTL), LogoutTokenIssuer.Lifetime];

        Assert.True(SigningKeySchedule.RetainFor >= lifetimes.Max() + JwksCacheDuration);
    }

    [Fact]
    public void PublishLead_CoversTheJwksCacheTwice_AndFitsIntoTheRotation()
    {
        Assert.InRange(SigningKeySchedule.PublishLead, 2 * JwksCacheDuration, SigningKeySchedule.RotationInterval);
    }

    [Fact]
    public void ProductionCheck_RequiresSharedDataProtectionKeys()
    {
        var without = ProductionSettingsCheck.ValidateServer(Configuration([]));
        var with = ProductionSettingsCheck.ValidateServer(Configuration(new() { ["Authora:DataProtection:KeysPath"] = "/var/lib/authora/keys" }));

        Assert.Contains("Authora:DataProtection:KeysPath", without, StringComparison.Ordinal);
        Assert.Null(with);
    }

    private static IConfiguration Configuration(Dictionary<string, string?> values)
    {
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }
}
