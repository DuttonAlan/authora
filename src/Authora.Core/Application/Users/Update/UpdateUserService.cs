// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Abstractions;
using Authora.Core.Application.Audit;
using Authora.Core.Application.Authorization;
using Authora.Core.Application.Email;
using Authora.Core.Application.Exceptions;
using Authora.Core.Application.UserAttributes;
using Authora.Core.Domain.Entities;

namespace Authora.Core.Application.Users.Update;

/// <summary>
///     The Service to update an existing User.
/// </summary>
/// <remarks>
///     A new Email is no longer verified, and a verification link is sent to it in the background if
///     <see cref="EmailVerificationSender.ShouldSendAutomatically"/> allows it. An invited User gets a new invitation
///     instead, because the one sent to the old address stops working.
/// </remarks>
/// <param name="userRepository">An Instance of a IUserRepository to update a User.</param>
/// <param name="privilegeGuard">The guard that checks that the caller holds all Permissions of the User.</param>
/// <param name="emailVerificationSender">Sends a link to confirm a new Email.</param>
/// <param name="invitationSender">Sends an invited User a new invitation.</param>
/// <param name="userAttributeValues">Validates and sets the values of custom User attributes.</param>
/// <param name="auditLog">The audit log to record the change.</param>
public sealed class UpdateUserService(
    IUserRepository userRepository,
    PrivilegeGuard privilegeGuard,
    EmailVerificationSender emailVerificationSender,
    InvitationSender invitationSender,
    UserAttributeValues userAttributeValues,
    IAuditLog auditLog)
{
    /// <summary>
    ///     Updates an existing User.
    /// </summary>
    /// <param name="id">Id of the User.</param>
    /// <param name="request">The request to update the User.</param>
    /// <param name="cancellationToken">CancellationToken to cancel the request.</param>
    /// <returns>Whether the new invitation was sent, or null if the User needed none.</returns>
    /// <exception cref="NotFoundException">Thrown when the User does not exist.</exception>
    /// <exception cref="ConflictException">Thrown when the User is deleted, or the new Email is already used by another User.</exception>
    /// <exception cref="Domain.Exceptions.DomainValidationException">Thrown when a value is empty, only whitespace, too long, the Email is not valid, or an attribute does not exist or its value does not fit it.</exception>
    /// <exception cref="ForbiddenException">Thrown when the caller may not act on the User, or would change their own value of an attribute that Users may not edit.</exception>
    public async Task<UpdateUserResponse?> ExecuteAsync(
        Guid id,
        UpdateUserRequest request,
        CancellationToken cancellationToken = default)
    {
        User user;
        EmailMessage? verification = null;
        EmailMessage? invitation = null;
        bool needsInvitation;

        await using (var transaction = await privilegeGuard.BeginChangeAsync(cancellationToken))
        {
            user = await userRepository.GetUserById(id, cancellationToken)
                ?? throw new NotFoundException($"User '{id}' was not found.");

            DeletedUserGuard.EnsureNotDeleted(user);

            string?[] fields =
            [
                request.Email is null ? null : "Email",
                request.FirstName is null ? null : "First Name",
                request.LastName is null ? null : "Last Name",
                request.Attributes is null ? null : "Attributes"
            ];
            var sentFields = fields.OfType<string>().ToList();

            await privilegeGuard.EnsureCanActOnUserAsync(
                user.Id,
                AuditEntry.ForUser(AuditEventTypes.Users.Updated, user.Id, FormatDetails(sentFields, emailChanged: false)),
                cancellationToken);

            var emailChanged = false;

            if (request.Email is not null)
            {
                var normalizedEmail = User.Normalize(request.Email);

                if (normalizedEmail != user.NormalizedEmail)
                {
                    if (await userRepository.EmailExists(normalizedEmail, cancellationToken))
                    {
                        throw new ConflictException("The Email is already used by another User.");
                    }

                    emailChanged = true;
                }

                user.SetEmail(request.Email);
            }

            if (request.FirstName is not null)
            {
                user.SetFirstName(request.FirstName);
            }

            if (request.LastName is not null)
            {
                user.SetLastName(request.LastName);
            }

            IReadOnlyList<string>? changedAttributes = null;

            if (request.Attributes is not null)
            {
                // Joins the transaction above and holds the lock on the definitions until it is committed.
                await using var attributeTransaction = await userAttributeValues.BeginChangeAsync(cancellationToken);
                var changed = await userAttributeValues.SetAsync(user, request.Attributes, cancellationToken);

                // Checked with the changed values only, because a form sends all of them. Nothing is saved yet.
                await privilegeGuard.EnsureCanChangeAttributesAsync(
                    user.Id,
                    changed,
                    AuditEntry.ForUser(AuditEventTypes.Users.Updated, user.Id, FormatDetails(sentFields, emailChanged: false)),
                    cancellationToken);

                changedAttributes = [.. changed.Select(attribute => attribute.Name)];
            }

            auditLog.Record(AuditEntry.ForUser(AuditEventTypes.Users.Updated, user.Id, FormatDetails(sentFields, emailChanged, changedAttributes)));

            await userRepository.SaveChangesAsync(cancellationToken);

            needsInvitation = emailChanged && user.IsInvitationPending;

            // Joins the transaction, so the link is only issued if the change is committed.
            if (needsInvitation)
            {
                invitation = invitationSender.IsAvailable && user.CanSignIn
                    ? await invitationSender.PrepareAsync(user, cancellationToken)
                    : null;
            }
            else if (emailChanged && emailVerificationSender.ShouldSendAutomatically(user))
            {
                verification = await emailVerificationSender.PrepareAsync(user, cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }

        if (needsInvitation)
        {
            return new UpdateUserResponse(
                invitation is not null && await invitationSender.TrySendAsync(user, invitation, cancellationToken));
        }

        if (verification is not null)
        {
            await emailVerificationSender.QueueAsync(user, verification, "the Email was changed", cancellationToken);
        }

        return null;
    }

    private static string? FormatDetails(List<string> sentFields, bool emailChanged, IReadOnlyCollection<string>? changedAttributes = null)
    {
        var fields = changedAttributes is null ? sentFields : sentFields.Where(field => field != "Attributes").ToList();

        if (fields.Count == 0 && changedAttributes is not { Count: > 0 })
        {
            return null;
        }

        // Only the Names of changed attributes, never their values.
        string?[] parts =
        [
            fields.Count == 0 ? null : $"Fields: {string.Join(", ", fields)}",
            changedAttributes is null ? null : UserAttributeAuditDetails.ChangedValues(changedAttributes)
        ];
        var details = string.Join(". ", parts.OfType<string>());

        details = emailChanged ? $"{details}. The new Email is not verified" : details;

        return UserAttributeAuditDetails.Shorten(details);
    }
}
