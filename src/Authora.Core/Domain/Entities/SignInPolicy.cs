// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

namespace Authora.Core.Domain.Entities;

/// <summary>
///     Represents how Users sign in: which first steps are offered and when a second step is needed. There is at most
///     one; without it, the defaults apply (password only, a second step for Users who set one up).
/// </summary>
/// <remarks>
///     External identity providers are not part of it: each is turned on and off on its own.
/// </remarks>
public sealed class SignInPolicy
{
    /// <summary>
    ///     The Id of the only policy.
    /// </summary>
    public static readonly Guid SingletonId = new("00000000-0000-0000-0000-000000000001");

    private SignInPolicy()
    {
    }

    /// <summary>
    ///     The fixed Id.
    /// </summary>
    public Guid Id { get; private set; } = SingletonId;

    /// <summary>
    ///     Whether Users sign in with their Email and password.
    /// </summary>
    public bool PasswordEnabled { get; private set; } = true;

    /// <summary>
    ///     Whether Users sign in with a code sent to their verified Email instead of a password.
    /// </summary>
    public bool EmailCodeEnabled { get; private set; }

    /// <summary>
    ///     Whether Users sign in with a passkey alone. It counts as both steps, because the device also checks a PIN,
    ///     fingerprint or face.
    /// </summary>
    public bool PasskeyEnabled { get; private set; }

    /// <summary>
    ///     Whether every User needs multi-factor authentication to sign in to an application. Users without a second
    ///     factor set one up.
    /// </summary>
    public bool RequireMfa { get; private set; }

    /// <summary>
    ///     Date and time of creation in UTC.
    /// </summary>
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;

    /// <summary>
    ///     Date and time of the last change in UTC.
    /// </summary>
    public DateTime? ModifiedAt { get; set; }

    /// <summary>
    ///     Whether Authora itself offers a way to sign in. Without one, only external identity providers are left.
    /// </summary>
    public bool HasOwnMethod => PasswordEnabled || EmailCodeEnabled || PasskeyEnabled;

    /// <summary>
    ///     Creates the policy that applies until another one is saved.
    /// </summary>
    /// <returns>The default policy.</returns>
    public static SignInPolicy CreateDefault() => new();

    /// <summary>
    ///     Replaces all settings.
    /// </summary>
    /// <param name="passwordEnabled">See <see cref="PasswordEnabled"/>.</param>
    /// <param name="emailCodeEnabled">See <see cref="EmailCodeEnabled"/>.</param>
    /// <param name="passkeyEnabled">See <see cref="PasskeyEnabled"/>.</param>
    /// <param name="requireMfa">See <see cref="RequireMfa"/>.</param>
    public void Update(bool passwordEnabled, bool emailCodeEnabled, bool passkeyEnabled, bool requireMfa)
    {
        PasswordEnabled = passwordEnabled;
        EmailCodeEnabled = emailCodeEnabled;
        PasskeyEnabled = passkeyEnabled;
        RequireMfa = requireMfa;
    }

    /// <summary>
    ///     Describes the settings for the audit log.
    /// </summary>
    /// <returns>The settings as text.</returns>
    public string Describe()
    {
        return $"Password {OnOff(PasswordEnabled)}, code by email {OnOff(EmailCodeEnabled)}, passkey {OnOff(PasskeyEnabled)}, "
            + $"multi-factor authentication for everyone {OnOff(RequireMfa)}";
    }

    private static string OnOff(bool value) => value ? "on" : "off";
}
