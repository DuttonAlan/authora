# Audit events

Authora records security-relevant events in the table `audit.events`. Events are only ever added: neither the API nor the admin interface can change or delete them, and a [hash chain](../explanation/audit-log-integrity.md) detects changes made in the database. The cleanup deletes them after `Authora:Cleanup:AuditRetention` (365 days by default).

## Event types

The outcome is `Succeeded` unless a row says otherwise. A failed event has the reason in its Details. Codes, secrets, tokens and keys are never recorded, see [Rules](#rules).

### Sign-in and account

The target is the User, if known.

| Type | Recorded when |
|---|---|
| `account.sign-in` | A sign-in succeeded or failed. The Details name the Session and its authentication methods, e.g. `Session … (pwd otp)`. With an external identity provider, the methods contain `fed` and the Details also name the provider. Failed: unknown Email, wrong password, locked out, cannot sign in, wrong second factor. |
| `account.sign-in-pending` | The first step was correct and the sign-in waits for the second factor, or a signed-in User started a step-up. The Details name the pending sign-in, and the provider if there is one. |
| `account.sign-in-code-requested` | A code to sign in was sent by email. Failed: none was sent. An unknown Email is not recorded. |
| `account.step-up` | A signed-in User completed an additional factor for their Session, which got a new token. The Details name the Session and its methods. Failed: wrong second factor, locked out. |
| `account.locked-out` | The User was locked out after failed sign-ins, wrong second factors or wrong current passwords. |
| `account.signed-out` | The User signed out at `/account/logout`. The Grants approved in the Session were revoked. |
| `account.signed-out-by-client` | An application signed the User out (RP-initiated logout). The Details name the Client, and whether the User confirmed or an `id_token_hint` of the Session was sent. The Grants approved in the Session were revoked. |
| `account.invitation-accepted` | An invited User chose their password, which also verified their Email. Failed: the link does not work. |
| `account.password-changed` | A User changed their own password. The Details name the Session that stays valid; all others and all tokens were revoked. Failed: wrong current password, locked out. |
| `account.password-reset-requested` | A reset link was sent after a request at `/account/forgot-password`, with its expiry in the Details. Recorded by the background handling, with the IP address of the request. Failed: unknown Email (without a target), the User cannot sign in, too many links for the address in the last hour, the email could not be sent. |
| `account.password-reset` | A User set a new password with a reset link. All Sessions and tokens were revoked and a lockout ended. Failed: unknown, expired, used or replaced link (without a target), the User cannot sign in. |
| `account.email-verification-requested` | A signed-in User asked for a new verification link and it was sent, with its expiry in the Details. Failed: too many links in the last hour (also when the link for a changed Email was held back), the email could not be sent. |
| `account.email-verified` | A User confirmed their Email with a verification link. Failed: unknown, expired, used or replaced link (without a target), the User cannot sign in. |
| `account.profile-updated` | A User changed their name or language. The Details name the changed fields, e.g. `Fields: First Name` or `Fields: Language (de)`; `browser` when the pages follow the browser again. |
| `account.email-changed` | A User changed their Email. The Details name the Session and whether the new address is not verified, but not the addresses. Failed: wrong current password, locked out, the Email is used by another User. |

### Multi-factor authentication

The target is the User. A reset by an administrator is `user.mfa-reset`.

| Type | Recorded when |
|---|---|
| `mfa.enrolled` | A User set up an authenticator app and got 10 recovery codes. |
| `mfa.verified` | A code of the authenticator app was accepted, for the second step of a sign-in or step-up or for the removal, in addition to their own events. Failed: wrong code, code already used, wrong or already used recovery code, no app set up, secret cannot be decrypted. |
| `mfa.recovery-code-used` | A recovery code stood in for the app or a passkey. The Details say how many are left. |
| `mfa.recovery-codes-regenerated` | A User generated a new set; the previous codes stopped working. |
| `mfa.removed` | A User removed the app; all other Sessions and tokens ended. Failed: wrong code, locked out. |

### Passkeys

The target is the User; the Details name the passkey by its Id, never its public key, challenge or response. Removals by administrators are `user.passkey-removed` and `user.mfa-reset`.

| Type | Recorded when |
|---|---|
| `passkey.registered` | A User registered a passkey. The Details name its method (`hwk` or `swk`), the AAGUID of the authenticator and how many new recovery codes the User got. Failed: malformed response, unknown, used or expired challenge, wrong origin, already registered. |
| `passkey.renamed` | A User renamed a passkey. |
| `passkey.removed` | A User removed a passkey; all other Sessions and tokens ended. |
| `passkey.used` | A passkey was accepted for a sign-in or step-up, in addition to their own events. The Details name its method. |
| `passkey.failed` | A passkey response was rejected. Outcome `Failed`: malformed response, unknown, used or expired challenge, not a passkey of the User, wrong signature or origin, or a signature counter that did not increase, a sign of a cloned authenticator. |

### External identity providers

A sign-in through a provider is an `account.sign-in` with the method `fed`.

| Type | Recorded when |
|---|---|
| `account.external-sign-in-failed` | A sign-in, sign-up or link through a provider failed (outcome `Failed`), see the reasons below. The target is the User if known, otherwise the provider. The subject at the provider is never recorded. |
| `external-identity.linked` | An account at a provider was linked. The target is the User. The Details name the link, the provider and how: `via account page`, or `via sign-in prompt` when the account had the User's verified Email and the User then signed in to link it. |
| `external-identity.unlinked` | The link was removed, `by the User` or `by an administrator`. The target is the User. Existing Sessions stay. |
| `identity-provider.created`, `identity-provider.updated`, `identity-provider.deleted`, `identity-provider.enabled`, `identity-provider.disabled` | An administrator changed a provider. The target is the provider; the Details name its Slug, and for `updated` whether the Client Secret was set or removed, never the secret. |

Reasons of `account.external-sign-in-failed`:

- **The flow:** no flow cookie or it expired, wrong `state`, an `iss` parameter of another Issuer, no code, the provider was disabled.
- **The provider:** it returned an error (only the code is recorded), the token request failed, its Client Secret cannot be decrypted, or the ID Token is invalid (wrong signature or unknown key, `iss`, `aud`, `azp`, expired, `iat` outside the sign-in, missing `nonce`).
- **The account is not linked:** sign-up is turned off, the provider reported no verified Email, the domain is not allowed (for Google: the Workspace domain `hd`), or the Email belongs to a User who must sign in to link it (target: that User).
- **The link:** the pending link was completed by another User, or the link conflicts with an existing one or arrived in another Session.
- **The User:** cannot sign in or is locked out.

### Consents and Sessions

The target is the User.

| Type | Recorded when |
|---|---|
| `consent.granted` | A User approved Scopes for a third-party Client that their Consent did not contain yet. The Details name the Client and the added Scopes. `actorClientId` is the approved Client. |
| `consent.revoked` | The User or an administrator revoked a Consent. The Details name the Client, the number of revoked Grants and the Scopes. `actorClientId` is the Client the revocation came through, e.g. the admin interface, and empty for the account page. |
| `session.revoked` | A single Session was ended from elsewhere, by the User at `/account/security` (one event per Session) or by an administrator; the actor tells which. The Grants approved in it were revoked. The Details name the Session. Signing out of the current Session is `account.signed-out`, signing a User out everywhere `user.sessions-revoked`. |

### Attacks on tokens

The outcome is always `Failed`.

| Type | Recorded when |
|---|---|
| `oauth.authorization-code-reused` | An Authorization Code was used a second time. |
| `oauth.refresh-token-reused` | A Refresh Token was used a second time. |
| `oauth.dpop-proof-replayed` | A DPoP proof that was already accepted was sent again, at the token or pushed authorization request endpoint, UserInfo or the admin API, and rejected. The target is the Client. The Details name the thumbprint of the proof's key and the request, never the proof. |

### Users

The target is the User.

| Type | Recorded when |
|---|---|
| `user.created` | An administrator created a User. The Details say if the User was invited by email. |
| `user.registered` | A person created their own account with the link of a [self-registration](../how-to/allow-self-registration.md). The actor is the new User; the Details say whether a password was set. |
| `user.provisioned` | A User was created on their first sign-in through an identity provider that allows sign-up, without a password and with the account linked. The Details name the provider, the link and the default Groups. |
| `user.updated` | An administrator changed the Email or name. The Details name the changed fields. |
| `user.activated`, `user.deactivated`, `user.unlocked`, `user.deleted` | An administrator did this. |
| `user.self-deleted` | A User deleted their own account. The actor is the User; the Details name the Session. |
| `user.data-exported` | A User downloaded their data. The actor is the User; the Details name the Session. |
| `user.sessions-revoked` | An administrator signed the User out everywhere. |
| `user.invitation-sent` | The mail server accepted the invitation. Failed: it could not be sent. |
| `user.password-set` | An administrator set a password. |
| `user.password-reset-sent` | The mail server accepted a reset link sent by an administrator. Failed: it could not be sent. |
| `user.email-verification-sent` | A verification link was sent. By an administrator: once the mail server accepted it, or failed. Automatically after `user.created` or a changed Email: once queued, with `Sent automatically, because …` in the Details, or failed if the queue was full. |
| `user.email-marked-verified` | An administrator marked the Email as verified. |
| `user.mfa-reset` | An administrator removed the authenticator app, the recovery codes and the passkeys; all Sessions and tokens ended. The Details say what was removed. |
| `user.passkey-removed` | An administrator removed one passkey; all Sessions and tokens ended. The Details name the passkey. |
| `user.role-assigned`, `user.role-removed` | The [admin role](admin-api.md#admin-roles) changed. For `user.role-assigned`, the Details name the new and the previous role. |
| `user.api-role-assigned`, `user.api-role-removed` | An API Role was assigned or removed. The Details name the API Role and its API. |

### Groups, API Roles and Scopes

The target is the changed object.

| Type | Recorded when |
|---|---|
| `group.created`, `group.updated`, `group.deleted` | A Group changed. The Details of `group.updated` name the Group and `IsReleased`, whether its Name is released in the `groups` claim. |
| `group.member-added`, `group.member-removed` | A member was added or removed. |
| `group.api-role-assigned`, `group.api-role-removed` | An API Role was assigned or removed. The Details name the API Role and its API. |
| `api-role.created`, `api-role.updated`, `api-role.deleted` | An API Role changed. Deleting also deletes its assignments. The Details name it and its API. |
| `scope.created`, `scope.updated`, `scope.deleted` | A Scope changed. |

### Clients

The target is the Client.

| Type | Recorded when |
|---|---|
| `client.registered`, `client.deleted`, `client.enabled`, `client.disabled` | An administrator did this. |
| `client.updated` | The settings changed. The Details name the Client, whether pushed authorization requests and DPoP are required, its Back-Channel Logout URI, and for an API its Resource Identifier, whether the resource parameter is required, the Access Token format and the maximum JWT Access Token lifetime. URIs longer than 300 characters are shortened. Also recorded when the links or logo on the sign-in and consent pages change, with the Details `Homepage …, privacy policy …, terms of service …`, `Logo set: <type>, <size> bytes` or `Logo removed`. |
| `client.redirect-uri-added`, `client.redirect-uri-removed`, `client.post-logout-redirect-uri-added`, `client.post-logout-redirect-uri-removed` | A Redirect URI or Post-logout Redirect URI changed. |
| `client.scope-allowed`, `client.scope-disallowed`, `client.scope-served`, `client.scope-no-longer-served` | The allowed or served Scopes changed. |
| `client.secret-created`, `client.secret-revoked` | A Secret was created or revoked. |
| `client.marked-first-party`, `client.marked-third-party` | The consent screen was turned off or on. |
| `client.pkce-made-optional`, `client.pkce-required` | PKCE was made optional or required again. |
| `client.mfa-required`, `client.mfa-no-longer-required` | *Require MFA* was turned on or off. |
| `client.token-issued` | The Client got an Access Token for itself (`client_credentials`). The Details name the Grant, the expiry, `Bearer` or `DPoP-bound to key …`, the Scopes and the audience as Client Ids: Authora is the nil UUID `00000000-0000-0000-0000-000000000000`, and beyond 10 only the number is given. |
| `client.backchannel-logout-failed` | Authora gave up sending a Logout Token: after the last attempt, or without sending once older than a day or for an HTTP URI while HTTP is not allowed. Outcome `Failed`, without an actor. The Details name the User, the number of attempts and the last error. The Client may still consider the User signed in. |

### Settings, keys and system

| Type | Recorded when |
|---|---|
| `branding.updated` | The appearance changed. The Details list the product name, accent color, color scheme, whether the application is shown and the footer links; links longer than 200 characters are shortened. |
| `branding.logo-changed`, `branding.logo-removed` | The logo changed. The Details of `branding.logo-changed` name its type and size. |
| `sign-in-policy.updated` | The sign-in policy changed. The Details list every setting; changes by `recover-admin` say so. |
| `registration-policy.updated` | The registration policy changed. The Details list both settings, e.g. `Registration on, account deletion by Users on`. |
| `signing-key.created` | A signing key was created. The Details name when it starts to sign. |
| `signing-key.activated`, `signing-key.removed` | A key started to sign, or left the JWKS. |
| `signing-key.retired` | A key stopped signing. The Details name until when it stays published. |
| `signing-key.revoked` | A key was revoked. The Details name its state before. |
| `audit.exported` | The audit log was exported. The Details name the range, the Area filter and the number of events. Failed: the export was cut off before its trailer. See [Export](#export). |
| `system.administrator-bootstrapped` | The first administrator was created. |
| `system.administrator-recovered` | The command `recover-admin` was run on the server. The target is the administrator; the Details list the removed second factors. |
| `system.client-bootstrapped` | The Client of the admin interface was created. |
| `system.audit-chain-truncated` | The cleanup deleted old events from the start of the chain, see [Audit log integrity](../explanation/audit-log-integrity.md#retention-without-breaking-the-chain). |

Registrations are not audited until the account is created (`user.registered`): anyone can send them without signing in, so they are only [logged](log-events.md#registration).

The targets of `sign-in-policy.updated` and `registration-policy.updated` are `sign-in-policy` and `registration-policy`. The target of `branding.*` is `branding` with the fixed Id `00000000-0000-0000-0000-000000000001`, that of `signing-key.*` is `signing-key` with the `kid`. The Details of `signing-key.*` start with the reason: `Scheduled`, `Manual` (an administrator started a rotation), `Revoked` or `Recovery` (the active key could not be decrypted). Scheduled changes have no actor.

## Fields

| Field | Content |
|---|---|
| `occurredAt` | Time (UTC). |
| `type` | One of the types above. |
| `outcome` | `Succeeded` or `Failed`. |
| `actorUserId`, `actorClientId` | The User and Client of the Access Token or Session that caused the event. At the token endpoint, the Client that called it. Empty for events of Authora itself. |
| `ipAddress` | The client's IP address. Behind a reverse proxy, only correct with `Authora:ForwardedHeaders`. |
| `targetType`, `targetId` | The object: `user`, `group`, `scope`, `client`, `api-role`, `identity-provider`, `branding`, `sign-in-policy`, `registration-policy`, `signing-key` or `audit-chain-link`, and its Id (`kid` for keys). |
| `details` | A short description, e.g. the name of an assigned Role. |

The Email of the acting User and the name of the acting Client are looked up when reading, so they are current and not copied into the log.

## Rules

- Changes are recorded in the same database transaction as the change itself, so an event exists if and only if the change was saved.
- Requests that change nothing (e.g. assigning a Role that is already assigned) and rejected requests record nothing, except for the cases below.
- Back-channel logout notifications are not recorded when they are queued or delivered, only when Authora gives up (`client.backchannel-logout-failed`); the event that ended the Session, e.g. `account.signed-out`, `session.revoked` or `user.sessions-revoked`, stands for the notification. Deliveries are in the [log](log-events.md#back-channel-logout).
- Failed sign-ins, failed password changes, password reset requests, reset and verification links that send or change nothing, `user.invitation-sent`, `user.password-reset-sent` and `user.email-verification-sent` (after the email is sent or queued) and token reuse are recorded immediately, independent of other changes, with outcome `Failed`.
- Sign-in events have the User as their *target*, because nobody is signed in yet when they occur. Search by `targetId` to see a User's sign-ins. `account.password-changed` also has the User as its target, and as its actor. So do `account.invitation-accepted`, `account.password-reset-requested`, `account.password-reset` and `account.email-verified`, without an actor, and `account.email-verification-requested`, `account.profile-updated`, `account.email-changed`, `user.self-deleted` and `user.data-exported`, with the signed-in User as their actor. A User's own download at `/account/data` contains the events with them as target or actor.
- **Never recorded:** passwords, Session tokens, codes, reset and verification links and their tokens, Access and Refresh Tokens, Client Secrets, private keys. The Email of a failed sign-in or reset request for an unknown account is not recorded either, because it may be a password typed into the wrong field, or the address of someone without an account.

## Search

Every [admin role](admin-api.md#admin-roles), also `Viewer`, can search, count, verify and export the events.

`GET /api/audit-events`. The newest events come first.

| Parameter | Matches |
|---|---|
| `type` | A type (`user.created`) or an area (`user` matches `user.*`). |
| `actorUserId` | Events caused by this User. |
| `targetType`, `targetId` | Events about this object. |
| `outcome` | `Succeeded` or `Failed`. |
| `from`, `to` | `from` ≤ time < `to`, ISO 8601 with offset, e.g. `2026-10-01T00:00:00Z`. |
| `page`, `pageSize` | Page from 1; 1 to 200 events per page, default 50. |

## Activity

`GET /api/audit-events/activity` counts the events per hour, type and outcome, e.g. for charts of sign-ins per day. The admin interface shows its overview with it.

| Parameter | Meaning |
|---|---|
| `from`, `to` | Required. `from` ≤ time < `to`, ISO 8601 with offset. `from` is rounded down to the full minute and starts the first hour; the period may be at most 92 days long. |
| `type` | Optional. A type (`account.sign-in`) or an area (`account` matches `account.*`); all events if left out. |

The hours are counted from `from`, so a client that sends its local midnight gets its own hours and can add them up into the days of its time zone, also at an offset such as +05:30 (`from=2026-11-21T00:00:00+05:30` gives hours that start at :30 UTC). `hour` is the start of the hour in UTC. Hours without events are left out:

```json
{
  "from": "2026-11-20T18:30:00Z",
  "to": "2026-12-04T18:30:00Z",
  "buckets": [
    { "hour": "2026-12-04T09:30:00Z", "type": "account.sign-in", "outcome": "Succeeded", "count": 42 },
    { "hour": "2026-12-04T09:30:00Z", "type": "account.sign-in", "outcome": "Failed", "count": 3 }
  ]
}
```

`400` if `from` or `to` is missing, `from` is not before `to`, or the period is longer than 92 days.

## Verification

`GET /api/audit-events/verification` recomputes the hash chain from its first remaining link.

| Parameter | Description |
|---|---|
| `checkpointSequence`, `checkpointHash` | Optional. A checkpoint from log event 11001, to detect a rebuilt or cut-off chain. |

| Response member | Description |
|---|---|
| `isIntact` | `true` if the chain verifies. |
| `firstSequence`, `lastSequence`, `lastHash` | The range of the chain and the hash of its last link. |
| `eventsChecked` | Number of links checked. |
| `brokenAtSequence`, `problem` | Where and why the chain is broken, if it is. |
| `unsealedEvents` | Events older than the sealing interval plus a minute that are not in the chain. Should be `0`. |
| `checkpointMatches` | Whether the chain matches the given checkpoint; `null` without one. |

See [Check the integrity of the audit log](../how-to/verify-the-audit-log.md).

## Export

`GET /api/audit-events/export?from=…&to=…&type=…` writes the events of a range as NDJSON (`application/x-ndjson`): one JSON object per line, in the order of the chain. `from` must be before `to`, and the range may be at most 31 days long. `type` filters by Area as on the search page. The endpoint is limited to 10 requests per minute and client IP address.

Each event line has the fields `id`, `occurredAt`, `type`, `outcome`, `actorUserId`, `actorClientId`, `ipAddress`, `targetType`, `targetId` and `details`, which are the fields of the table above, and the chain fields `sequence`, `previousHash` and `hash`. The hash covers exactly the fields of the line, so each line can be checked on its own, see [below](#how-the-hash-is-computed). The export does not contain the Email of the actor or the name of the actor's Client, so it can be stored without the personal data of the search page.

Events that are not sealed into the chain yet are left out. They are counted as `unsealedEvents` in the trailer, the last line:

```json
{"export":{"from":"2026-12-01T00:00:00.0000000Z","to":"2026-12-06T00:00:00.0000000Z","type":null,"count":412,"unsealedEvents":2,"firstSequence":1027,"lastSequence":1438,"chainHead":{"sequence":1438,"hash":"0d8d9a35…"}}}
```

`chainHead` is the last link of the chain when the export was written, or `null` if the chain is empty. The trailer is the last line of a complete export; an export without it was cut off. Every export is recorded as `audit.exported`, also when it was cut off.

### How the hash is computed

`hash` is the SHA-256 hash, in lowercase hex, of a JSON array without whitespace, encoded as UTF-8. It has these elements in this order:

`sequence` (a number), `previousHash`, `id`, `occurredAt`, `type`, `outcome`, `actorUserId`, `actorClientId`, `ipAddress`, `targetType`, `targetId`, `details`

`occurredAt` has six fractional digits here (`2026-12-01T08:15:30.123456Z`), and missing values are `null`. Strings are escaped as .NET's `System.Text.Json` does by default: characters outside ASCII and `"`, `&`, `'`, `+`, `<`, `>` and `` ` `` are written as `\uXXXX` with uppercase hex digits, a backslash as `\\`, and line breaks and tabs in their short form. `previousHash` of an event is the `hash` of the event before it; that of Sequence 1 is 64 zeros.
