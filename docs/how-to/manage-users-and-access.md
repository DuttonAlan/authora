# Manage users and access

This guide covers the everyday tasks in the admin interface: adding users, giving them administrative rights through Roles and Groups, and locking them out. Each task names the Permission it needs; the `admin` Role has all of them.

> Roles, Groups and Permissions control what a User may do **in Authora's admin API and interface**. Roles and Permissions are never passed on to your applications; for those, use [API Roles](#give-users-roles-in-an-api) and [released Groups](#release-groups-to-applications). See [the access model](../explanation/access-model.md).

## Add a User

**Users** → **New User** (`users.create`). Enter the Email and the first and last name, and leave **Invite by email** on. The person gets a link that works for 7 days, chooses their own password and signs in. You never learn the password, and using the link also verifies their address.

Until then, the User shows as **Invited**. You can already assign Roles and Groups.

- **The invitation expired or got lost:** open the User and choose **Send invitation again** (`users.create`). Older invitations stop working. The person can also use **Forgot password?** on the sign-in page.
- **You mistyped the address:** correct the Email in the **Profile** panel. A new invitation goes to the new address, and the old one stops working.
- **You deactivated the User or used Sign out everywhere:** this ends the invitation. Send it again, after activating the User.

Without [email delivery](../reference/configuration.md#email), or with **Invite by email** turned off, enter an initial password of 12 to 128 characters that is not a common one. Give it to the person through a secure channel.

## Verify a User's Email

Applications read `email_verified` to decide whether to trust a User's Email, e.g. before linking accounts. It is `true` only once the address is verified; the User page shows the state under **Account** → **Email**.

When [email delivery](../reference/configuration.md#email) is configured, accepting an [invitation](#add-a-user) verifies the address. A User created with a password gets a link to confirm it instead, valid for 24 hours. Changing a User's Email to a different address makes it unverified again and sends a link to the new address.

Users change their own name at `/account` and their own Email at `/account/email` (e.g. `https://auth.example.com/account`), no Permission needed. An Email change needs their current password; the new address is unverified until they open the link, and the old address gets a notice of the change. See [Profile and email change](../reference/oauth-endpoints.md#profile-and-email-change). See [Email verification](../reference/configuration.md#email-verification) for the settings.

If the User missed the link, open the User (`users.update`) and use the **Profile** panel:

- **Send verification link**: sends a new link; older ones stop working. Needs email delivery.
- **Mark as verified**: sets the address as verified without a link, e.g. for addresses you already know from another system. Only do this if you are sure the address belongs to the person: applications may let whoever has a verified address take over an account with the same Email.

## Change or set a password

Users change their own password at `/account/password` on Authora (e.g. `https://auth.example.com/account/password`), after entering the current one; the admin interface links there from the lock icon next to **Sign out**. They stay signed in in that browser and are signed out everywhere else, and if email is configured, they get a notification. A wrong current password counts towards the lockout like a failed sign-in. Share the link with your users; no Permission is needed.

Users who forgot their password follow **Forgot password?** on the sign-in page and get a link by email that works for 30 minutes. The link is offered only when [email delivery](../reference/configuration.md#email) is configured; turn it off with `Authora:PasswordReset:SelfServiceEnabled=false`, see [Password reset](../reference/configuration.md#password-reset). Setting a new password with the link signs the User out everywhere and ends a lockout.

To help a User yourself, open the User (`users.set-password`) and either:

- **Send reset link**: the User gets the same email and chooses the password themselves, so you never learn it. Their current password keeps working until they use the link. Needs email delivery; if the mail server cannot be reached, the admin interface shows an error.
- **Set password**: you choose the new password and give it to the User through a secure channel. This signs the User out everywhere, including the browser they use.

Users who signed up through an [identity provider](add-an-external-identity-provider.md#let-people-sign-up) have no password (**Password: None** on their page and in the list). They sign in through their linked account and can set a password themselves at `/account/password`, after a recent sign-in, or with **Forgot password?**; you can also send them a reset link or set one.

## Manage linked accounts

The **Linked accounts** panel of a User lists their accounts at identity providers: the provider, the Email the provider reported when the account was linked, when it was linked and last used. **Remove** (`users.manage-access`) a link, e.g. after the account at the provider was compromised or belongs to someone else: the User can no longer sign in through it. Existing Sessions stay, so use **Sign out everywhere** as well if the account was misused. A User without a password keeps their last linked account, their only way to sign in (`409`); set a password or send a reset link first.

Users link and unlink accounts themselves at **Security → Linked accounts**, or by signing in to their User once when an account with their Email arrives. An Email alone never links an account.

## Reset two-step verification

Users set up an authenticator app and add passkeys themselves on their account page. If someone lost their phone and has no recovery code left, open the User → **Two-step verification** → **Reset two-step verification** (`users.reset-mfa`). This removes the app, the recovery codes and the passkeys and signs them out everywhere; they then sign in with the password alone and set up a second factor again. For a single lost security key, **Remove** just that passkey in the same panel. See [Require multi-factor authentication](require-multi-factor-authentication.md). If a passkey was their only way to sign in, [send a setup link](configure-sign-in.md#let-a-user-back-in-who-lost-their-passkey).

## Give someone administrative rights

The simplest way: open the User → assign the Role `admin` (`users.assign-roles`).

For narrower rights, create a Role with only the Permissions needed:

1. **Roles** → **New Role** (`roles.create`), e.g. `support` with the display name `Support`.
2. Open the Role and grant Permissions (`roles.grant-permissions`), e.g. `users.read` and `users.manage-access`. The full list is in the [admin API reference](../reference/admin-api.md#permissions).
3. Assign the Role to Users, or to a Group.

The `admin` Role is a System Role: it always has every Permission, its Permissions cannot be changed, and it cannot be deleted or assigned to a Group. Authora also refuses to remove the last User who can still sign in as an administrator.

## Use Groups

A Group gives all its members the Roles assigned to the Group.

1. **Groups** → **New Group** (`groups.create`).
2. Open the Group, assign Roles (`groups.assign-roles`), and add members by searching for Users (`groups.manage-members`).

A User's page shows their effective Permissions and where each one comes from: a direct Role or a Group.

Changes take effect with the next request: the admin API loads the User's Permissions on every call and never caches them, so nobody has to sign in again.

## Give users roles in an API

An API (a Client with a Resource Identifier, see [Protect an API](protect-an-api.md#_4-give-the-api-a-resource-identifier)) can define its own Roles, which Authora releases as the claim `roles` in Access Tokens meant for that API. They have nothing to do with Authora's admin Roles.

1. Open the API's Client → **Roles** → **New Role** (`clients.update`), e.g. the Name `manager` (what the API sees, cannot be changed later) and the display name `Order manager`.
2. Assign it on a User's page under **API Roles**: choose the API, then the Role (`users.assign-api-roles`). Or assign it to a Group on the Group's page, so every member has it (`groups.assign-api-roles`; adding members to a Group with API Roles then needs it too). Only an administrator can give API Roles to themselves, directly or through a Group they are in, and only an administrator can give them to a default Group of an identity provider.

The User's page lists all their API Roles and whether each is direct or from a Group. An API that introspects tokens sees a change at its next check; an API with JWT Access Tokens sees it in the User's next token, so at the latest after the JWT lifetime. Deleting a Role, or the API, removes all its assignments.

## Release Groups to applications

Applications can also learn which Groups a User is in, e.g. to show a team's dashboard. Only Groups you release are passed on:

1. Open the Group → **Edit** → check **Release to applications** → **Save** (`groups.update`).
2. Allow the System Scope `groups` for the application's Client (`clients.update`). The application requests it like `profile`, and the User approves it on the consent screen.

The application then gets the claim `groups` with the Names of the User's released Groups in the ID Token and at UserInfo, and APIs get it at introspection and in JWT Access Tokens of such Grants. Groups that are not released never appear.

## Store more about Users

Applications often need more than a name and an Email, e.g. a department or an employee number. Define it once as a *User attribute* and release it with a Scope:

1. Open **Settings** → **User attributes** → **New attribute** (`user-attributes.manage`). The **Claim name** is the claim name applications see, e.g. `department`; it cannot be changed later, nor can the **Type** (Text, Number, Yes or no, Date or List of texts). Names of standard claims such as `email` or `phone_number`, and names that applications use for authorization such as `role` or `permissions`, are refused ([list](../reference/admin-api.md#user-attributes)); use [API Roles](#give-users-roles-in-an-api) for that. A **Pattern** (a regular expression) and a **Maximum length** check texts, e.g. `[A-Z]{2}-[0-9]{4}` for employee numbers.
2. Check **Users may change it on their account page** if people should fill it in themselves: their account page (`/account`) then shows it under **More information**. Otherwise only administrators set it, and Users only see it there once it has a value. Applications must not use an attribute that Users may change to decide what a User may do; the admin interface warns you when a Scope releases one.
3. Set values on the User's page in the panel **Attributes** → **Save attributes** (`users.update`), or with `attributes` at `PUT /api/users/{id}`. A value that does not fit the type or rules is refused; clearing a field removes the value. Only an administrator can change their own value of an attribute that Users may not change themselves.
4. Open the Scope that should release it, e.g. `profile` or your own `hr`, and check the attribute under **Edit** → **Released User attributes** (`scopes.update`). Applications that get the Scope then find the claim in ID Tokens and at UserInfo, and APIs that serve the Scope in JWT Access Tokens and at introspection. See [User attributes](../reference/openid-connect.md#user-attributes).

Users see the attributes on the consent screen. If you add one to a Scope later, they are asked again before a third-party application gets it; first-party applications get it right away.

If you clear **Users may change it on their account page** later, the values that Users entered stay and look as if an administrator had set them, to Users and to applications. Check **Remove the current value from … User(s)** in the same form to start without them.

Deleting an attribute removes its value from every User and from every Scope. The audit log records which attributes changed, never their values.

## Approve self-registered Users

If [self-registration](allow-self-registration.md) requires approval, new accounts wait in the state *Awaiting approval*: filter the Users list by it. On the page of the User, **Approve** (`users.manage-access`) lets them sign in and emails them; **Reject and delete** (`users.delete`) removes the account.

## Lock someone out

| Task | Action | Effect |
|---|---|---|
| Temporarily block | **Deactivate** (`users.manage-access`) | Signs the User out everywhere and blocks sign-in until **Activate**. |
| End all sessions | **Sign out everywhere** (`users.manage-access`) | Ends all Sessions and revokes all tokens of the User, in every application. |
| End one session | **Sign out** in the **Sessions** panel (`users.manage-access`) | Ends one Session, e.g. on a lost device, and revokes the tokens of the applications used in it; the other Sessions stay. The panel lists every active Session with its device, IP address, sign-in time, last activity and applications. |
| Cut off one application | **Revoke** in the **Consents** panel (`users.manage-access`) | Revokes the User's Consent for the Client and its tokens for the User. The User is asked again on the next sign-in to it. |
| Stop sign-in through a provider | **Remove** in the **Linked accounts** panel (`users.manage-access`) | The User can no longer sign in through that account; Sessions stay. Not for the last linked account at an enabled provider of a User without a password. |
| Remove for good | **Delete** (`users.delete`) | Deletes the User and all their Sessions, tokens and Consents. Their Email can be used again. |
| Undo a lockout | **Unlock** (`users.manage-access`) | After 5 failed sign-ins in a row, a User is locked out for 15 minutes, in the browser they normally use only if the failures happened there; this ends it early. A password reset by email ends it too. |

Users can do the same themselves: under **Devices** on `/account/security` they see where they are signed in and sign out another device or all other devices. Point a User who reports a lost phone or a strange sign-in there first, then have them change their password.

## Answer data protection requests

People can ask what you store about them (GDPR Art. 15 and 20) and ask you to delete it (Art. 17). In Authora they do both themselves, no Permission needed; point them to the section **Your data** on `/account` (e.g. `https://auth.example.com/account`):

- **Download my data** at `/account/data` needs a recent sign-in, and their second factor if they have one. It gives them a JSON file with their profile (including their User attributes), the addresses Authora sent links to, their Roles, Groups and API Roles, the applications they allowed, linked accounts, passkeys and authenticator app (names and dates only), the devices where they are signed in, and the audit events about them or by them. It contains no passwords, codes, keys or hashes. Of events where an administrator acted, it does not say who, nor from which IP address. See [Data export and account deletion](../reference/oauth-endpoints.md#data-export-and-account-deletion) for every field.
- **Delete account** at `/account/delete` needs a recent sign-in, their second factor if they have one, and their Email typed to confirm. It has the effect of **Delete** above, and they get an email that their account was deleted. The last administrator cannot delete themselves.

Self-service deletion is on for a new installation. After an upgrade from a version without it, it is off until you turn it on. To change it, e.g. turn it off because accounts are managed by HR, open **Security** → **Registration** and check or clear **Let Users delete their account** (`registration.update`), or send `allowAccountDeletion` to `PUT /api/registration-policy`. While it is off, you delete Users on request yourself with **Delete** (`users.delete`).

What deleting does not remove:

- **Audit events** stay until `Authora:Cleanup:AuditRetention` (365 days by default) has passed: the audit log is insert-only and hash-chained, so its events cannot be changed. They keep the User Id, but the User's Email and name are replaced by placeholders, so an event no longer says who the person was without other records. Events that recorded an IP address keep it until then.
- **Sessions, tokens and one-time links** are revoked at once and removed by the cleanup after `Authora:Cleanup:Retention` (7 days by default), with the IP addresses stored with the Sessions.
- **Data in your applications**: Authora sends back-channel logout to Clients that support it, but each application keeps its own data about the User. Handle the request there too.
- **Backups** of the database still contain the User until they expire, see [Back up and restore](back-up-and-restore.md).

Mention these retention periods in your privacy notice.

## Find out what happened

Every page links to its **Audit log**: open a User and follow the link to see their sign-ins and every change made to them. See [Audit events](../reference/audit-events.md).
