// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

namespace Authora.Core.Domain.Entities;

/// <summary>
///     Represents whether people can create their own account on the sign-in pages (self-registration), and whether
///     Users can delete it again. There is at most one; without it, the defaults apply (registration off, deletion on).
/// </summary>
/// <remarks>
///     Kept apart from the <see cref="SignInPolicy"/>: that policy is replaced as a whole, and registration has
///     Permissions of its own. Whether email delivery is configured, which registration needs, is checked by the
///     services, not here.
/// </remarks>
public sealed class RegistrationPolicy
{
    /// <summary>
    ///     The Id of the only policy.
    /// </summary>
    public static readonly Guid SingletonId = new("00000000-0000-0000-0000-000000000002");

    private RegistrationPolicy()
    {
    }

    /// <summary>
    ///     The fixed Id.
    /// </summary>
    public Guid Id { get; private set; } = SingletonId;

    /// <summary>
    ///     Whether people can create their own account. Defaults to off.
    /// </summary>
    public bool Enabled { get; private set; }

    /// <summary>
    ///     Whether a new account cannot sign in until an administrator approves it. Defaults to off.
    /// </summary>
    public bool RequireApproval { get; private set; }

    /// <summary>
    ///     Whether signed-in Users can delete their own account at <c>/account/delete</c>. Defaults to on
    ///     for a new installation; the upgrade of an installation that has Users saves a policy with it off. Applies to
    ///     every User, also those an administrator created; administrators can delete Users either way.
    /// </summary>
    public bool AllowAccountDeletion { get; private set; } = true;

    /// <summary>
    ///     Date and time of creation in UTC.
    /// </summary>
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;

    /// <summary>
    ///     Date and time of the last change in UTC.
    /// </summary>
    public DateTime? ModifiedAt { get; set; }

    /// <summary>
    ///     Creates the policy that applies until another one is saved.
    /// </summary>
    /// <returns>The default policy.</returns>
    public static RegistrationPolicy CreateDefault() => new();

    /// <summary>
    ///     Replaces all settings.
    /// </summary>
    /// <param name="enabled">See <see cref="Enabled"/>.</param>
    /// <param name="requireApproval">See <see cref="RequireApproval"/>.</param>
    /// <param name="allowAccountDeletion">See <see cref="AllowAccountDeletion"/>.</param>
    public void Update(bool enabled, bool requireApproval, bool allowAccountDeletion)
    {
        Enabled = enabled;
        RequireApproval = requireApproval;
        AllowAccountDeletion = allowAccountDeletion;
    }

    /// <summary>
    ///     Describes the settings for the audit log.
    /// </summary>
    /// <returns>The settings as text.</returns>
    public string Describe()
    {
        return $"Registration {OnOff(Enabled)}, approval by an administrator {OnOff(RequireApproval)}, account deletion by Users {OnOff(AllowAccountDeletion)}";
    }

    private static string OnOff(bool value) => value ? "on" : "off";
}
