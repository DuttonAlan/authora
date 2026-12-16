# Admin API

The admin API under `/api/*` manages Authora. The admin interface uses it, and scripts can too; see [Call the admin API](../how-to/call-the-admin-api.md).

- **Authentication:** an Access Token of Authora with the Scope `authora.admin` and `{Issuer}/api` in its audience (any token requested without `resource`, or with `resource={Issuer}/api`; otherwise `401 invalid_token`, see [Resources](oauth-endpoints.md#resources)), as `Authorization: Bearer …`, or for a DPoP-bound token as `Authorization: DPoP …` with a proof in the `DPoP` header that has `ath` and the method and URL of the request ([RFC 9449](https://www.rfc-editor.org/rfc/rfc9449); a bound token sent as `Bearer`, or an invalid proof, gets `401` with `WWW-Authenticate: Bearer error="invalid_token"` or `DPoP error="invalid_dpop_proof"`, see [DPoP](oauth-endpoints.md#dpop)). ID Tokens and Session cookies are not accepted. With `Authora:Mfa:RequireForAdministrators`, the token of a User with an admin role must come from a sign-in with two factors, whichever Client it was issued to; otherwise `403` with `WWW-Authenticate: Bearer error="insufficient_user_authentication", acr_values="urn:authora:acr:mfa"` ([RFC 9470](https://www.rfc-editor.org/rfc/rfc9470)), and the Client sends the User to `/oauth/authorize` again. The admin interface's own cookie is accepted only together with the header `X-Authora-Admin: 1` from the same origin.
- **Authorization:** the User of the token needs an [admin role](#admin-roles). `GET` requests need `Viewer` or `Administrator`, all others `Administrator`. Only `GET /api/me` needs none. The role is loaded on every request, so a change applies at once. Most changes to Users, Groups and identity providers check it again right before they are saved.
- **Format:** JSON in and out; enums as strings. Errors are [problem details](https://www.rfc-editor.org/rfc/rfc9457): `400` (validation), `401`, `403` (the admin role does not allow the request; without a body, unless the role was lost while the request was running), `404`, `409` (conflict with the current state).
- **Lists:** `GET /api/users` and `GET /api/audit-events` are paged: they take `page` (from 1) and `pageSize` and return `{"items": […], "total": n}`. The other lists return a plain JSON array.
- **No CORS:** the admin API cannot be called from other origins in a browser.
- **Schema:** the OpenAPI document and Swagger UI (`/swagger`) are served in `Development`.

## Admin roles

A User has one admin role or none. The roles are fixed, and Groups do not give one.

| Role | Rights |
|---|---|
| none | No access. Only `GET /api/me` answers. |
| `Viewer` | Every `GET` request, including the audit log, its export and its verification. |
| `Administrator` | Everything. |

The last administrator who can sign in cannot be deactivated or deleted, or lose the role (`409`). A request refused because of the role is not recorded in the audit log.

For roles in your own applications, use [API Roles](#api-roles).

## Current User

| Endpoint | Description |
|---|---|
| `GET /api/me` | The signed-in User and their admin role (`role`: `Viewer`, `Administrator` or `null`), and `emailEnabled`: whether email delivery is configured, and `passwordEnabled`: whether Users sign in with a password. |

## Users

| Endpoint | Description |
|---|---|
| `GET /api/users` | List; filter by `state` (`Active`, `Inactive`, `Deactivated`, `Deleted`) and `search` (part of the Email, first or last name). `pageSize` 1 to 100, default 25. Each item has `hasPassword` and `invitationPending`. |
| `GET /api/users/{id}` | Details, including `emailVerified` and `emailVerifiedAt` (`null` while the Email is not verified), and `hasPassword` (`false` for a User who signed up through an identity provider and has not set a password), and `invitationPending` (`true` until an invited User has chosen a password), and `locale`, the language the User chose for the pages and emails (`null` for none), and `role`, the [admin role](#admin-roles) (`null` for none). `hasSignInMethod` is `false` if the User has no way to sign in under the [sign-in policy](#sign-in-policy); send them a setup link with `POST /api/users/{id}/invitation`. |
| `POST /api/users` | Create, with `email`, `firstName`, `lastName` and optionally an initial `password` (12 to 128 characters, not a common one, nor [known from a data breach](configuration.md#breached-passwords) if that check is on). Without `password`, the User is [invited by email](oauth-endpoints.md#invitations) to choose it (`400` if email delivery is not configured). The response has the `id` and `invitationSent`: `true`, `false` if the User was created but the mail server did not accept the email, or `null` with a password. With a password, a verification link is sent in the background (see [Email verification](oauth-endpoints.md#email-verification)). |
| `POST /api/users/{id}/invitation` | Send the invitation again; earlier ones stop working. `204` once the mail server accepted the email; `409` if email delivery is not configured, the User is deactivated or deleted, or already has a password or signed in; `502` if the mail server could not be reached or rejected the email. Also sends a setup link to a User who has no way to sign in anymore, e.g. after their passkey was removed. |
| `PUT /api/users/{id}` | Change Email or name. A different Email is no longer verified and gets a new verification link, or a new invitation if the User is still invited (then `200` with `invitationSent` instead of `204`; after `false`, send it again with `POST /api/users/{id}/invitation`); a change of upper and lower case keeps the verification. |
| `POST /api/users/{id}/email-verification` | Email the User a link to confirm their address (see [Email verification](configuration.md#email-verification)); earlier links stop working. `204` once the mail server accepted the email; `409` if email delivery is not configured, the User is deactivated or deleted, or the Email is already verified; `502` if the mail server could not be reached or rejected the email. |
| `POST /api/users/{id}/email-verified` | Mark the Email as verified without a link, so `email_verified` becomes `true`. Applications may trust a verified Email to belong to the User, so only mark addresses the User is known to own. Open verification links stop working. Idempotent; `409` if the User is deleted. |
| `DELETE /api/users/{id}` | Delete; ends all Sessions and tokens. |
| `POST /api/users/{id}/deactivate` | Block sign-in and end all Sessions and tokens. |
| `POST /api/users/{id}/activate` | Allow sign-in again. |
| `POST /api/users/{id}/unlock` | End a lockout after failed sign-ins, also in browsers that count on their own. `lockoutEndAt` of the User is the latest of these lockouts. |
| `POST /api/users/{id}/revoke-sessions` | Sign out everywhere: end all Sessions and tokens. |
| `GET /api/users/{id}/sessions` | The active Sessions of the User, the most recently used first: browser and operating system (parsed from the `User-Agent` at sign-in, `null` if unknown), IP address of the sign-in, sign-in, last authentication and last activity time, expiry, authentication methods, and the Clients that received tokens in each. Ended Sessions are not listed. |
| `DELETE /api/users/{id}/sessions/{sessionId}` | End a single Session, like signing out on that device: its Grants are revoked and its Clients get a back-channel logout. The other Sessions stay. Idempotent; `404` if the User has no such Session. |
| `PUT /api/users/{id}/password` | Set a new password, following the same rules as at `POST /api/users` (`400` otherwise); ends all Sessions and tokens. |
| `POST /api/users/{id}/password-reset` | Email the User a link to choose a new password themselves (see [Password reset](configuration.md#password-reset)). The current password keeps working until the link is used, and earlier links stop working. `204` once the mail server accepted the email; `409` if email delivery is not configured or the User is deactivated or deleted; `502` if the mail server could not be reached or rejected the email (the server log has the reason). |
| `PUT /api/users/{id}/role` | Set the [admin role](#admin-roles), body `{"role": "Viewer"}` or `{"role": "Administrator"}`. `409` if the User is the last administrator who can sign in and would become a Viewer, or is deleted. |
| `DELETE /api/users/{id}/role` | Remove the admin role. Succeeds also without one; `409` for the last administrator who can sign in. |
| `GET /api/users/{id}/api-roles` | [API Roles](#api-roles) assigned directly and through Groups, with their API (`clientId`, `clientName`), `isDirect` and `groups`. |
| `PUT /api/users/{id}/api-roles/{apiRoleId}` | Assign an API Role. |
| `DELETE /api/users/{id}/api-roles/{apiRoleId}` | Remove a directly assigned API Role; one from a Group stays. |
| `GET /api/users/{id}/groups` | Groups the User is a member of. |
| `GET /api/users/{id}/consents` | Consents: the third-party Clients the User approved, with `clientId`, `clientName`, the approved `scopes` (each with `id`, `name`, `displayName`), `createdAt` and `modifiedAt` (Scopes last added). |
| `DELETE /api/users/{id}/consents/{clientId}` | Revoke the Consent for a Client and the User's Grants for it, so its tokens for the User stop working and the User is asked again. Idempotent. |
| `GET /api/users/{id}/mfa` | Multi-factor authentication: `enabled` (the User completes a second factor after the password: they have an authenticator app or a passkey), `authenticatorApp` (`enrolledAt`, `lastUsedAt`; `null` without an app, an unfinished setup does not count), `recoveryCodes` (`remaining`, `total`, `createdAt`, `lastUsedAt`; `null` without codes) and `passkeys`, oldest first (`id`, `name`, `createdAt`, `lastUsedAt`, `isSynced` (may be synced to other devices, records `swk` instead of `hwk`), `aaGuid` (the authenticator model, all zeros if unknown), `transports`; empty without passkeys). Never the secret, the codes, or the credential Ids and public keys of passkeys. |
| `DELETE /api/users/{id}/mfa` | Reset multi-factor authentication, e.g. after the User lost their phone and their recovery codes: removes the authenticator app, the recovery codes and all passkeys, and ends all Sessions and tokens. The User then signs in without a second step until they set up a new one; if a passkey was their only way to sign in, send a setup link. Idempotent; `409` if the User is deleted. See [Require multi-factor authentication](../how-to/require-multi-factor-authentication.md). |
| `DELETE /api/users/{id}/passkeys/{passkeyId}` | Remove one passkey, e.g. on a lost security key; the other passkeys and the authenticator app stay. Ends all Sessions and tokens. `404` if the User has no such passkey, `409` if the User is deleted. |
| `GET /api/users/{id}/external-identities` | Accounts at identity providers linked to the User, in the order they were linked: `id`, `providerId`, `providerName`, `providerSlug`, `isProviderEnabled`, `email` (as the provider reported it when the account was linked; only for display), `createdAt`, `lastUsedAt`. Never the `sub` at the provider. |
| `DELETE /api/users/{id}/external-identities/{identityId}` | Remove a linked account: the User can no longer sign in through it. Existing Sessions stay; end them with `revoke-sessions` if needed. `404` if the User has no such link; `409` if the User is deleted, or has no other way to sign in under the sign-in policy (set a password or send a reset link first). |

Every endpoint above that ends Sessions revokes them explicitly, with the Grants approved in them, and notifies their Clients that have a Back-Channel Logout URI (see [Back-channel logout](openid-connect.md#back-channel-logout)).

## Groups

| Endpoint | Description |
|---|---|
| `GET /api/groups` | List. |
| `GET /api/groups/{id}` | Details, with `isReleased` and API Roles (`apiRoles`). |
| `POST /api/groups` | Create, with `name` (`a-z`, `0-9`, `.`, `_`, `-`), `displayName`, `description`. |
| `PUT /api/groups/{id}` | Change `name`, `displayName`, `description` or `isReleased` (release the Group's Name in the [`groups` claim](openid-connect.md#groups)). |
| `DELETE /api/groups/{id}` | Delete. |
| `PUT /api/groups/{id}/api-roles/{apiRoleId}` | Assign an [API Role](#api-roles) to every member. |
| `DELETE /api/groups/{id}/api-roles/{apiRoleId}` | Remove an API Role. |
| `GET /api/groups/{id}/members` | Members. |
| `PUT /api/groups/{id}/members/{userId}` | Add a member. |
| `DELETE /api/groups/{id}/members/{userId}` | Remove a member. |

## Scopes

| Endpoint | Description |
|---|---|
| `GET /api/scopes` | List. |
| `GET /api/scopes/{id}` | Details. |
| `POST /api/scopes` | Create, with `name`, `displayName` (shown on the consent screen), `description`. |
| `PUT /api/scopes/{id}` | Change the display name or description. |
| `DELETE /api/scopes/{id}` | Delete. `409` while Clients use it, unless `?force=true`, which removes it from them. System Scopes cannot be deleted. |

## Clients

| Endpoint | Description |
|---|---|
| `GET /api/clients` | List, with `resourceIdentifier` for APIs. |
| `GET /api/clients/{id}` | Details, including Redirect URIs, Post-logout Redirect URIs, Scopes, Secrets (without values), `isFirstParty`, `isPkceOptional`, `requiresMfa`, `requiresPushedAuthorizationRequests`, `requiresDpop`, `isAdminInterface` (the Client of the admin interface), `backchannelLogoutUri`, `backchannelLogoutSessionRequired`, `resourceIdentifier`, `requiresResourceIndicator`, `accessTokenFormat`, `maxAccessTokenLifetime`, and how Users see the application: `clientUri`, `policyUri`, `tosUri` and `logoUrl` (`null` without a logo). |
| `POST /api/clients` | Register, with `name`, `type` (`Public` or `Confidential`), and optionally `grantTypes` (`authorization_code`, `refresh_token`, `client_credentials`; default the first two, see below), `accessTokenTTL`, `refreshTokenTTL` (seconds), `redirectUris`, `postLogoutRedirectUris`, `scopeIds`. For a Confidential Client, the response contains its first Secret, once. |
| `PUT /api/clients/{id}` | Change name, Grant Types, token lifetimes, the back-channel logout, the API settings or whether pushed authorization requests or DPoP are required; omitted or `null` members stay unchanged. `client_credentials` cannot be newly allowed while first-party (`409`); keeping or removing it can. `backchannelLogoutUri`: absolute, without fragment or user information, HTTPS (`400` otherwise), or `""` to remove it; see [Back-channel logout](openid-connect.md#back-channel-logout). `backchannelLogoutSessionRequired` only records whether the Client needs `sid`, which Authora always sends. `resourceIdentifier` makes a Confidential Client an API ([RFC 8707](https://www.rfc-editor.org/rfc/rfc8707)), named by other Clients with `resource`: absolute, HTTPS (HTTP only with `Authora:OAuth:AllowHttpResourceIdentifiers`), without query, fragment or user information, not `{Issuer}/api` (`400` otherwise, also for a Public Client), unique (`409`), or `""` to remove it, which also resets `requiresResourceIndicator`, `accessTokenFormat` and `maxAccessTokenLifetime`. Like serving a Scope, it decides which tokens the Client sees at introspection. `requiresResourceIndicator`: tokens are meant for the API only if `resource` named it; needs a Resource Identifier (`400`). See [Resources](oauth-endpoints.md#resources). `accessTokenFormat`: `Opaque` (default) or `Jwt` ([RFC 9068](https://www.rfc-editor.org/rfc/rfc9068)) for tokens meant for exactly this API; `Jwt` needs a Resource Identifier (`400`). `maxAccessTokenLifetime`: seconds, 1 to 86400, default 900; caps the lifetime of JWT Access Tokens for the API; needs a Resource Identifier (`400`). See [JWT Access Tokens](oauth-endpoints.md#jwt-access-tokens). `requiresPushedAuthorizationRequests`: the Client must push its authorization requests to `POST /oauth/par` ([RFC 9126](https://www.rfc-editor.org/rfc/rfc9126)); `/oauth/authorize` without `request_uri` is rejected with `invalid_request`. See [Pushed authorization requests](oauth-endpoints.md#pushed-authorization-requests). `requiresDpop`: every token request of the Client must carry a DPoP proof ([RFC 9449](https://www.rfc-editor.org/rfc/rfc9449)), so all its Access Tokens are bound to its key; a request without one is rejected with `invalid_dpop_proof`. It cannot be set for the admin interface's Client, which sends no proofs (`409`); it only protects the tokens at APIs that check the proofs. See [DPoP](oauth-endpoints.md#dpop). |
| `DELETE /api/clients/{id}` | Delete, with all its codes, Grants and API Roles. |
| `POST /api/clients/{id}/enable` | Enable. |
| `POST /api/clients/{id}/disable` | Disable; revokes all its Grants. |
| `PUT /api/clients/{id}/first-party` | Mark as first-party: no consent screen. See [Security model](../explanation/security-model.md#first-party-clients). |
| `DELETE /api/clients/{id}/first-party` | Mark as third-party again. |
| `PUT /api/clients/{id}/pkce-optional` | Let a Confidential Client send authorization requests without PKCE; `400` for a Public Client, `409` while first-party. See [PKCE](oauth-endpoints.md#pkce). |
| `PUT /api/clients/{id}/presentation` | Set the homepage, privacy policy and terms of service the sign-in and consent pages show next to the name, body `{"clientUri", "policyUri", "tosUri"}` (RFC 7591 names). All three are replaced; `null` or `""` removes one. Each must be an absolute HTTPS link (`400` otherwise, e.g. for `javascript:` or `http:`). |
| `PUT /api/clients/{id}/logo` | Set the logo shown next to the name, body `{"image": "<Base64>"}`: PNG, JPEG or WebP, at most 256 KiB, recognized from the content; `400` for SVG. Served publicly at `/clients/{id}/logo`. |
| `DELETE /api/clients/{id}/logo` | Remove the logo. Succeeds also without one. Deleting the Client deletes its logo. |
| `DELETE /api/clients/{id}/pkce-optional` | Require PKCE again. |
| `PUT /api/clients/{id}/mfa-required` | Require multi-factor authentication: Users step up or set up an authenticator app before the Client gets a code; `interaction_required` with `prompt=none`. Codes issued before without it can no longer be exchanged, and Grants issued before without it are revoked at their next refresh (`invalid_grant`), so the User signs in again with a second factor. See [Step-up and required MFA](openid-connect.md#step-up-and-required-mfa). |
| `DELETE /api/clients/{id}/mfa-required` | No longer require multi-factor authentication. |
| `POST /api/clients/{id}/redirect-uris` | Add a Redirect URI (not while first-party, and not the admin interface's `{Issuer}/admin/callback` for a Client that requires DPoP: `409`). |
| `DELETE /api/clients/{id}/redirect-uris` | Remove a Redirect URI. |
| `POST /api/clients/{id}/post-logout-redirect-uris` | Add a Post-logout Redirect URI, body `{"uri": "…"}`; same rules as Redirect URIs, also not while first-party. See [Logout](openid-connect.md#logout). |
| `DELETE /api/clients/{id}/post-logout-redirect-uris?uri=…` | Remove a Post-logout Redirect URI. |
| `PUT /api/clients/{id}/scopes/{scopeId}` | Allow a Scope (not while first-party). |
| `DELETE /api/clients/{id}/scopes/{scopeId}` | Disallow a Scope. |
| `PUT /api/clients/{id}/served-scopes/{scopeId}` | Let this Confidential Client introspect tokens with the Scope that are meant for it. Only tokens issued afterwards are meant for it. |
| `DELETE /api/clients/{id}/served-scopes/{scopeId}` | Stop serving the Scope. |
| `GET /api/clients/{id}/api-roles` | The [API Roles](#api-roles) of the Client, ordered by Name. |
| `POST /api/clients/{id}/api-roles` | Create an API Role, with `name` (unique per API, printable ASCII without spaces, `"` and `\`, like a Scope Name; cannot be changed), `displayName`, `description`. `409` if the Client has no Resource Identifier or the Name is taken. Returns `201` with the API Role. |
| `PUT /api/clients/{id}/api-roles/{apiRoleId}` | Change `displayName` or `description`. |
| `DELETE /api/clients/{id}/api-roles/{apiRoleId}` | Delete an API Role and its assignments. |
| `POST /api/clients/{id}/secrets` | Create a Secret, optionally with `expiresAt` (default 1 year, at most 2 years). The value is returned once. |
| `POST /api/clients/{id}/secrets/{secretId}/revoke` | Revoke a Secret. |

Grant Types: `refresh_token` requires `authorization_code`. `client_credentials` lets the Client obtain Access Tokens for itself, without a User (see [`grant_type=client_credentials`](oauth-endpoints.md#grant-type-client-credentials)); it is never allowed by default, and only for Confidential Clients (`400` otherwise).

### API Roles

An API (a Client with a Resource Identifier) defines its own Roles for its authorization, e.g. `manager` and `viewer`. They are assigned to Users and Groups, and a User's effective API Roles are the direct ones plus those of their Groups. They are released as `roles` only in Access Tokens whose audience is that API: live at [introspection](oauth-endpoints.md#introspection), when issued in [JWT Access Tokens](oauth-endpoints.md#jwt-access-tokens). They are never in ID Tokens or UserInfo, never in tokens without a User, and a deactivated or deleted User has none. API Roles are unrelated to Authora's admin roles and give no access to the admin API. Deleting the API deletes its API Roles.

## Identity providers

External OpenID Connect providers through which Users with a linked account sign in, see [Add an external identity provider](../how-to/add-an-external-identity-provider.md). Client Secrets are stored encrypted and never returned; responses only say whether one is set (`hasClientSecret`).

| Endpoint | Description |
|---|---|
| `GET /api/identity-providers` | List, in the order of the sign-in page (`sortOrder`, then `name`). |
| `GET /api/identity-providers/{id}` | Details: `name`, `slug`, `preset`, `issuer`, `clientId`, `hasClientSecret`, `scopes`, `isEnabled`, `sortOrder`, `redirectUri` (to register at the provider), `allowSignUp`, `allowedEmailDomains`, `defaultGroups` (`id`, `name`, `displayName`), `linkedIdentities`. |
| `POST /api/identity-providers` | Create, with `name`, `slug` (lowercase letters, digits and hyphens, at most 50; cannot be changed, because it is part of the Redirect URI `{Issuer}/account/external/{slug}/callback`), `preset` (`Generic` or `Google`), `issuer` (required for `Generic`; `Google` always uses `https://accounts.google.com`), `clientId`, and optionally `clientSecret`, `scopes` (default `openid email profile`; `openid` is always added), `sortOrder` (default 0), `isEnabled` (default `true`), and the sign-up settings `allowSignUp` (default `false`), `allowedEmailDomains` (default none) and `defaultGroupIds` (default none), see below. The discovery document of the Issuer is fetched once: `400` if it cannot be fetched, names another `issuer`, lacks an endpoint or key set, or the Issuer, its authorization endpoint, token endpoint or key set is not HTTPS. `409` for a used Slug. Every User who signs up joins the default Groups and gets their API Roles. The response contains the `id` and the `redirectUri`. |
| `PUT /api/identity-providers/{id}` | Change `name`, `issuer` (not for `Google`), `clientId`, `scopes`, `sortOrder`, `allowSignUp`, `allowedEmailDomains`, `defaultGroupIds`; omitted or `null` members stay unchanged. A new Issuer is checked like on creation. Linked accounts keep the `sub` values of the old Issuer, so whoever controls the new one can sign in as those Users: change it only to a new address of the same provider. The lists replace the current ones. |
| `DELETE /api/identity-providers/{id}` | Delete. `409` while accounts are linked through it: disable it instead, or have the Users unlink first. |
| `POST /api/identity-providers/{id}/enable` | Enable: shown on the sign-in page. |
| `POST /api/identity-providers/{id}/disable` | Disable: hidden, and sign-ins through it are rejected, also those already running. Linked accounts are kept. |
| `PUT /api/identity-providers/{id}/secret` | Set the Client Secret, body `{"clientSecret": "…"}` (at most 500 characters). |
| `DELETE /api/identity-providers/{id}/secret` | Remove the Client Secret: Authora then authenticates at the provider with its Client Id and PKCE only. |

## Branding

The appearance of the sign-in, consent and account pages: one for the whole server, see [Customize the sign-in pages](../how-to/customize-the-sign-in-pages.md). Until it is changed, the defaults apply (`Authora`, `#3451b2`, `System`, application shown, no links or logo). `productName` replaces "Authora" at the top of the pages; "Powered by Authora" is always shown at the bottom.

| Endpoint | Description |
|---|---|
| `GET /api/branding` | `productName`, `accentColor` (`#rrggbb`), `colorScheme` (`System`, `Light` or `Dark`), `showSignInTarget`, the footer links `privacyUrl`, `termsUrl` and `supportUrl`, `logoContentType` and `logoUrl` (`null` when not set), `modifiedAt`. |
| `PUT /api/branding` | Change all values at once: `productName` (at most 60 characters), `accentColor` and `colorScheme` are required; `showSignInTarget` (name the application on the sign-in and two-step verification pages; the consent screen always does) defaults to `false`; a missing or `null` footer link is removed. The footer links must be absolute HTTPS links, `supportUrl` may also be a `mailto:` address (`400` otherwise). White text on `accentColor` must reach a contrast of 4.5:1, otherwise `400` with a darker shade that works. This instance shows the change at once, other instances within 30 seconds. |
| `PUT /api/branding/logo` | Set the logo, body `{"image": "<Base64>"}`: PNG, JPEG or WebP, at most 256 KiB, recognized from the content. `400` for SVG or any other type. |
| `DELETE /api/branding/logo` | Remove the logo. Succeeds also without one. |

## Sign-in policy

How every User signs in, see [Choose how Users sign in](../how-to/configure-sign-in.md).

| Endpoint | Description |
|---|---|
| `GET /api/sign-in-policy` | `passwordEnabled` (default `true`), `emailCodeEnabled`, `passkeyEnabled`, `requireMfa` (default `false`), `emailEnabled` (whether email delivery is configured) and `modifiedAt`. |
| `PUT /api/sign-in-policy` | Replace the four settings, all required. `400` if they cannot work: no way to sign in is left, codes without email delivery, or passwords off without email delivery and without an enabled identity provider. `409` if the caller could not sign in anymore. |
| `POST /api/sign-in-policy/preview` | Same body, saves nothing. Returns `usersWithoutSignIn`: how many active Users could not sign in. Pending invitations do not count. |

While password, email code and passkey are all off, the last enabled identity provider cannot be disabled or deleted (`409`).

## Registration

Whether people can create their own account on the sign-in page, see [Allow self-registration](../how-to/allow-self-registration.md).

| Endpoint | Description |
|---|---|
| `GET /api/registration-policy` | `enabled` (default `false`), `allowAccountDeletion` (whether signed-in Users can delete their own account at `/account/delete`; default `true`), `emailEnabled` (whether email delivery is configured; without it, registration is not offered even when enabled) and `modifiedAt`. |
| `PUT /api/registration-policy` | Change the policy. `enabled` is required; `allowAccountDeletion` is optional and keeps its value when left out. `400` if `enabled` is `true` while email delivery is not configured. |

## Signing keys

The keys that sign ID Tokens, Logout Tokens and JWT Access Tokens, see [Rotate signing keys](../how-to/rotate-signing-keys.md). Private keys are never returned.

| Endpoint | Description |
|---|---|
| `GET /api/signing-keys` | `keys`: the keys, newest first, including removed ones. Each key has `id`, `keyId` (the `kid`), `algorithm` (`RS256`), `state` (`Next`, `Active`, `Retired`, `Removed` or `Revoked`), `createdAt`, `activatesAt` (when it signs or signed first), `retiresAt` (when it stopped signing; for the active key when it is due to), `removesAt` (for a retired key, when it leaves the JWKS), `removedAt` and `revokedAt`. |
| `POST /api/signing-keys/rotate` | Start a rotation now: creates a next key that is published at once and signs after 2 days. Returns the new key. `409` while a next key is waiting. |
| `POST /api/signing-keys/{id}/revoke` | Emergency: removes the key from the JWKS at once and deletes its private key. If it was the active key, the next key signs from now on, or a new key if there is none, without a lead time; tokens signed with the revoked key stop validating once Clients fetch the JWKS again. `204`; `404` for an unknown key; `409` if the key is no longer published. |

## Audit log and health

| Endpoint | Description |
|---|---|
| `GET /api/audit-events` | Search the audit log, see [Audit events](audit-events.md#search). |
| `GET /api/audit-events/activity` | Count the events per hour, type and outcome, see [Audit events](audit-events.md#activity). |
| `GET /api/audit-events/export` | Export the events of a range (at most 31 days) as NDJSON with their chain fields, see [Audit events](audit-events.md#export). Limited to 10 requests per minute and IP address. |
| `GET /api/audit-events/verification` | Verify the hash chain, see [Audit events](audit-events.md#verification). |
| `GET /health/details` | Full health report, see [Health checks](health-checks.md). |
