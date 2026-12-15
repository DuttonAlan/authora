// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.Security.Cryptography;

using Authora.Core.Application.Oidc;
using Authora.Infrastructure.Security;

using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Authora.Api.IntegrationTests;

/// <summary>
///     Checks that the key files of <see cref="OidcOptions.AdditionalKeyPaths"/> and the lifetimes of OpenID Connect are
///     validated at startup, so a missing, weak or wrong key stops the start. Needs no database.
/// </summary>
public sealed class AdditionalKeyFilesTests : IDisposable
{
    private readonly string _contentRoot = Directory.CreateTempSubdirectory("authora-keys-").FullName;

    public void Dispose()
    {
        Directory.Delete(_contentRoot, recursive: true);
    }

    [Fact]
    public void PublicAndPrivateKeys_AreAccepted_AlsoWithRelativePaths()
    {
        using var first = RSA.Create(2048);
        using var second = RSA.Create(2048);
        WriteKey("first.pem", first.ExportPkcs8PrivateKeyPem());

        var result = Validate("first.pem", WriteKey("second.pem", second.ExportSubjectPublicKeyInfoPem()));

        Assert.True(result.Succeeded, result.FailureMessage);
    }

    [Fact]
    public void KeyShorterThan2048Bits_IsRejected()
    {
        using var rsa = RSA.Create(1024);

        AssertFailure("at least 2048 bits", WriteKey("key.pem", rsa.ExportPkcs8PrivateKeyPem()));
    }

    [Fact]
    public void EncryptedKey_IsRejected()
    {
        using var rsa = RSA.Create(2048);
        var pem = rsa.ExportEncryptedPkcs8PrivateKeyPem(
            "password",
            new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 100_000));

        AssertFailure("unencrypted RSA key", WriteKey("key.pem", pem));
    }

    [Fact]
    public void NonRsaKey_IsRejected()
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);

        AssertFailure("unencrypted RSA key", WriteKey("key.pem", ecdsa.ExportPkcs8PrivateKeyPem()));
    }

    [Fact]
    public void SameKeyConfiguredTwice_IsRejected()
    {
        using var rsa = RSA.Create(2048);

        AssertFailure(
            "more than once",
            WriteKey("private.pem", rsa.ExportPkcs8PrivateKeyPem()),
            WriteKey("public.pem", rsa.ExportSubjectPublicKeyInfoPem()));
    }

    [Fact]
    public void MissingFile_IsRejected()
    {
        AssertFailure("cannot be read", "missing.pem");
    }

    [Fact]
    public void EmptyPath_IsReportedByTheOptionsValidatorOnly()
    {
        Assert.True(Validate(" ").Skipped);

        var result = new OidcOptionsValidator().Validate(null, new OidcOptions { AdditionalKeyPaths = [" "] });

        Assert.True(result.Failed);
        Assert.Contains("AdditionalKeyPaths", result.FailureMessage, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("00:00:00")]
    [InlineData("-00:01:00")]
    [InlineData("01:00:01")]
    public void OptionsValidator_RejectsIdTokenLifetimeOutOfRange(string lifetime)
    {
        var result = new OidcOptionsValidator().Validate(
            null,
            new OidcOptions { IdTokenLifetime = TimeSpan.Parse(lifetime, System.Globalization.CultureInfo.InvariantCulture) });

        Assert.True(result.Failed);
        Assert.Contains("IdTokenLifetime", result.FailureMessage, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("00:00:09")]
    [InlineData("01:00:01")]
    public void OptionsValidator_RejectsKeyReloadIntervalOutOfRange(string interval)
    {
        var result = new OidcOptionsValidator().Validate(
            null,
            new OidcOptions { KeyReloadInterval = TimeSpan.Parse(interval, System.Globalization.CultureInfo.InvariantCulture) });

        Assert.True(result.Failed);
        Assert.Contains("KeyReloadInterval", result.FailureMessage, StringComparison.Ordinal);
    }

    private ValidateOptionsResult Validate(params string[] paths)
    {
        return new OidcSigningKeysValidator(new TestHostEnvironment(_contentRoot))
            .Validate(null, new OidcOptions { AdditionalKeyPaths = [.. paths] });
    }

    private void AssertFailure(string message, params string[] paths)
    {
        var result = Validate(paths);

        Assert.True(result.Failed);
        Assert.Contains(message, result.FailureMessage, StringComparison.Ordinal);
    }

    private string WriteKey(string fileName, string pem)
    {
        var path = Path.Combine(_contentRoot, fileName);
        File.WriteAllText(path, pem);

        return path;
    }

    private sealed class TestHostEnvironment(string contentRootPath) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";

        public string ApplicationName { get; set; } = "Authora.Api";

        public string ContentRootPath { get; set; } = contentRootPath;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
