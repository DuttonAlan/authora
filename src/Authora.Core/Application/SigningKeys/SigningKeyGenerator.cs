// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.Security.Cryptography;

using Authora.Core.Abstractions;
using Authora.Core.Application.Oidc;
using Authora.Core.Domain.Entities;

namespace Authora.Core.Application.SigningKeys;

/// <summary>
///     Generates RSA signing keys and encrypts their private parts for storage.
/// </summary>
/// <param name="protector">Encrypts the private keys.</param>
public sealed class SigningKeyGenerator(ISigningKeyProtector protector)
{
    /// <summary>
    ///     The size of new keys in bits. Existing keys keep their size. Only tests change it.
    /// </summary>
    public int KeySize { get; internal init; } = 3072;

    /// <summary>
    ///     Generates a key for <see cref="SigningKey.Algorithm"/>.
    /// </summary>
    /// <param name="now">The current point in time (UTC).</param>
    /// <param name="activatesAt">From when the key signs (UTC).</param>
    /// <returns>The key, not yet saved.</returns>
    public ManagedSigningKey Generate(DateTime now, DateTime activatesAt)
    {
        using var rsa = RSA.Create(KeySize);

        var privateKey = rsa.ExportPkcs8PrivateKey();
        string protectedPrivateKey;

        try
        {
            protectedPrivateKey = protector.Protect(privateKey);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(privateKey);
        }

        return ManagedSigningKey.Create(
            SigningKey.ComputeKeyId(rsa.ExportParameters(includePrivateParameters: false)),
            SigningKey.Algorithm,
            rsa.ExportSubjectPublicKeyInfo(),
            protectedPrivateKey,
            now,
            activatesAt);
    }
}
