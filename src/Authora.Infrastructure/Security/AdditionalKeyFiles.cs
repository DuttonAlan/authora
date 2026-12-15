// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.Security.Cryptography;
using System.Text;

using Authora.Core.Application.Oidc;

namespace Authora.Infrastructure.Security;

/// <summary>
///     Reads the PEM files of <see cref="OidcOptions.AdditionalKeyPaths"/>, whose keys are published but never sign.
/// </summary>
internal static class AdditionalKeyFiles
{
    /// <summary>
    ///     Reads the files.
    /// </summary>
    /// <param name="settings">The settings with the paths.</param>
    /// <param name="contentRootPath">The directory relative paths are resolved against.</param>
    /// <returns>The full paths and contents.</returns>
    /// <exception cref="InvalidOperationException">Thrown when a file cannot be read.</exception>
    public static IReadOnlyList<KeyFile> Read(OidcOptions settings, string contentRootPath)
    {
        return [.. settings.AdditionalKeyPaths.Select(path => Read(Path.Combine(contentRootPath, path)))];
    }

    /// <summary>
    ///     Computes a hash of the paths and contents of the files, to detect changes without parsing them.
    /// </summary>
    /// <param name="files">The files.</param>
    /// <returns>The hash.</returns>
    public static string ComputeFingerprint(IReadOnlyList<KeyFile> files)
    {
        var builder = new StringBuilder();

        foreach (var file in files)
        {
            builder.Append(file.FullPath).Append('\n').Append(file.Pem).Append('\n');
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString())));
    }

    /// <summary>
    ///     Parses the files.
    /// </summary>
    /// <param name="files">The files.</param>
    /// <returns>The keys. The caller owns them and must dispose them.</returns>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when a file has no valid RSA key, or a key is configured twice.
    /// </exception>
    public static IReadOnlyList<SigningKey> Parse(IReadOnlyList<KeyFile> files)
    {
        var keys = new List<SigningKey>();

        try
        {
            foreach (var file in files)
            {
                var key = Parse(file);

                if (keys.Any(existing => existing.KeyId == key.KeyId))
                {
                    key.Dispose();
                    throw new InvalidOperationException($"The key in '{file.FullPath}' is configured more than once.");
                }

                keys.Add(key);
            }
        }
        catch
        {
            // Nobody else can dispose the keys loaded so far.
            keys.ForEach(key => key.Dispose());
            throw;
        }

        return keys;
    }

    private static KeyFile Read(string fullPath)
    {
        try
        {
            return new KeyFile(fullPath, File.ReadAllText(fullPath));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException($"The key file '{fullPath}' cannot be read: {exception.Message}", exception);
        }
    }

    private static SigningKey Parse(KeyFile file)
    {
        RSA? rsa = RSA.Create();

        try
        {
            rsa.ImportFromPem(file.Pem);

            var key = new SigningKey(rsa);
            rsa = null;

            return key;
        }
        catch (Exception exception) when (exception is ArgumentException or CryptographicException)
        {
            // The message of ImportFromPem never contains key material.
            throw new InvalidOperationException(
                $"The key file '{file.FullPath}' must contain one unencrypted RSA key of at least {SigningKey.MinKeySize} bits in PEM format: {exception.Message}",
                exception);
        }
        finally
        {
            rsa?.Dispose();
        }
    }

    /// <summary>
    ///     The content of a key file.
    /// </summary>
    /// <param name="FullPath">The full path of the file.</param>
    /// <param name="Pem">The PEM content. Can contain a private key, so it is never logged.</param>
    internal sealed record KeyFile(string FullPath, string Pem)
    {
        /// <summary>
        ///     Returns the path only, so the key is not written to logs by accident.
        /// </summary>
        /// <returns>A description of the file.</returns>
        public override string ToString() => $"KeyFile({FullPath})";
    }
}
