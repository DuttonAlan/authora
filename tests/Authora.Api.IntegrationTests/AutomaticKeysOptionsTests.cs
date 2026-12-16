// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Api.Security;
using Authora.Core.Application.Oidc;

using Microsoft.Extensions.Configuration;

namespace Authora.Api.IntegrationTests;

/// <summary>
///     Checks that the settings of the signing keys and the lifetime of ID Tokens are validated at startup. Needs no database.
/// </summary>
public sealed class AutomaticKeysOptionsTests
{
    private readonly OidcOptionsValidator _validator = new();

    [Fact]
    public void Defaults_AreValid()
    {
        var result = _validator.Validate(null, new OidcOptions());

        Assert.True(result.Succeeded, result.FailureMessage);
    }

    [Theory]
    [InlineData("00:00:00")]
    [InlineData("-00:01:00")]
    [InlineData("01:00:01")]
    public void IdTokenLifetimeOutOfLimits_IsRejected(string lifetime)
    {
        var result = _validator.Validate(
            null,
            new OidcOptions { IdTokenLifetime = TimeSpan.Parse(lifetime, System.Globalization.CultureInfo.InvariantCulture) });

        Assert.True(result.Failed);
        Assert.Contains("IdTokenLifetime", result.FailureMessage, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("00:00:09")]
    [InlineData("01:00:01")]
    public void KeyReloadIntervalOutOfLimits_IsRejected(string interval)
    {
        var result = _validator.Validate(
            null,
            new OidcOptions { KeyReloadInterval = TimeSpan.Parse(interval, System.Globalization.CultureInfo.InvariantCulture) });

        Assert.True(result.Failed);
        Assert.Contains("KeyReloadInterval", result.FailureMessage, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("RotationInterval", "12:00:00")]
    [InlineData("RotationInterval", "366.00:00:00")]
    [InlineData("PublishLead", "01:00:00")]
    [InlineData("PublishLead", "90.00:00:00")]
    [InlineData("RetainFor", "1.00:00:00")]
    public void ScheduleOutOfLimits_IsRejected(string setting, string value)
    {
        var keys = new AutomaticKeysOptions();
        typeof(AutomaticKeysOptions).GetProperty(setting)!.SetValue(keys, TimeSpan.Parse(value, System.Globalization.CultureInfo.InvariantCulture));

        var result = _validator.Validate(null, new OidcOptions { AutomaticKeys = keys });

        Assert.True(result.Failed);
        Assert.Contains(setting, result.FailureMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void RetainFor_CoversLongestTokenPlusJwksCache()
    {
        // JWT Access Tokens live up to a day, the JWKS is cached for an hour.
        var keys = new AutomaticKeysOptions { RetainFor = TimeSpan.FromHours(25) };

        var result = _validator.Validate(null, new OidcOptions { AutomaticKeys = keys });

        Assert.True(result.Succeeded, result.FailureMessage);
    }

    [Theory]
    [InlineData(1024)]
    [InlineData(3000)]
    public void UnsupportedKeySize_IsRejected(int keySize)
    {
        var result = _validator.Validate(null, new OidcOptions
        {
           
            AutomaticKeys = new AutomaticKeysOptions { KeySize = keySize }
        });

        Assert.True(result.Failed);
        Assert.Contains("KeySize", result.FailureMessage, StringComparison.Ordinal);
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
