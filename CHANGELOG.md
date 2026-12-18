# Changelog

All notable changes to Authora are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and Authora uses [Semantic Versioning](https://semver.org/spec/v2.0.0.html). Before 1.0, minor versions may contain breaking changes; they are listed under *Changed* or *Removed*.

## [Unreleased]

### Upgrading

- **The database must be created again. Databases of version 0.7.0 and earlier cannot be upgraded.** All migrations were replaced with a single one; on an old database it stops with an error and changes nothing. Users, Groups, applications, signing keys and the audit log are not taken over: save what you need through the admin API first, then follow [From version 0.7.0 or earlier](docs/how-to/upgrade-authora.md#from-version-070-or-earlier). Applications get a new Client Id and Client Secret, and Users a new password and a new `sub`.
- **The image `authora-migrator` is gone.** Apply the migrations with the server's image and the command `migrate`, e.g. `docker run --rm -e ConnectionStrings__Database=… ghcr.io/duttonalan/authora:<version> migrate`, or set `Authora__Database__MigrateAtStartup=true`. See [Apply database migrations and upgrade](docs/how-to/upgrade-authora.md).
- Remove `requireApproval` from scripts that call `PUT /api/registration-policy`. It is ignored, so a script that turns registration on now opens it without approval.
- Remove `emailCodeAfterPassword` from scripts that call `PUT /api/sign-in-policy`; it is ignored.
- Change scripts that use the admin API: `/api/roles`, `/api/permissions` and the endpoints `roles` and `permissions` of Users and Groups are gone. Set the admin role with `PUT /api/users/{id}/role`.
- Remove the settings under `Authora:Webhooks`; they no longer have an effect.
- Remove `Authora:Oidc:AdditionalKeyPaths`; it no longer has an effect. A leftover `Authora:Oidc:SigningKeyPath` is now ignored instead of stopping the start.
- **Remove the settings listed under *Removed* below; they no longer have an effect.** Authora always uses the previous default. Check these before you upgrade:
  - `Authora:Passwords:BreachCheck:Endpoint`: a mirror is no longer used. With `Enabled`, Authora sends the first 5 characters of password hashes to `api.pwnedpasswords.com`. Turn the check off if it must not.
  - `Authora:Telemetry:Logs`: logs are no longer sent with OTLP. Collect them from the console of the container.
  - `Authora:Telemetry:Metrics` and `Traces`: with `Enabled`, both are sent. Drop what you do not need in the Collector.
- **Turn off DPoP, pushed authorization requests and back-channel logout in your applications** (see *Removed*). `POST /oauth/par` answers `404`, a `DPoP` header at the token endpoint is ignored and the application gets a Bearer token, and applications are no longer told when a Session ends; their tokens are still revoked. Libraries that read the discovery document stop using them by themselves. Remove `Authora:OAuth:RequirePushedAuthorizationRequests` and the settings under `Authora:BackchannelLogout`.

### Added

- `Authora:Database:MigrateAtStartup`: Authora applies pending migrations when it starts, so an upgrade of a single instance is a backup, a new image and a restart. Off by default; the quick start turns it on.
- The command `migrate` of the server's image, which applies the migrations and exits. It needs only the connection string.
- Log events 7010 (the schema was migrated) and 7011 (migrations are pending at startup, with what to do).
- A small ASP.NET Core app that signs in with Authora, ready to run: [`examples/aspnet-core`](examples/aspnet-core/README.md).

### Changed

- The quick start no longer needs OpenSSL: `docker compose up` creates the self-signed certificates in `secrets/` if they are missing, and keeps existing ones. The same applies to [`examples/several-instances`](examples/several-instances/compose.yaml).
- **Access to the administration has two fixed roles: Viewer sees everything, Administrator can also change everything.** An administrator sets the role on the page of the User. Viewers can also read, export and verify the audit log, and need a second factor like administrators. See [Admin roles](docs/reference/admin-api.md#admin-roles).
- The menu of the admin interface is shorter: nine entries in three groups, with **Scopes** and **Signing keys** under **Advanced**. **Clients** is now called **Applications**; the addresses of all pages stay the same.
- **New application** (before: *Register Client*) asks only for a name, the type and the redirect address. Its page then shows the settings to copy and example code. New applications that sign Users in may ask for `openid`, `profile` and `email` without further steps. Token lifetimes and Grant Types are changed on the page of the application, under **Edit** → **Advanced**. The API is unchanged. See [Connect an application](docs/how-to/connect-an-application.md).
- **Sign-in** offers presets: password, code by email, password or code by email, password or passkey, and passkey only. **Custom** shows the single settings as before. See [Choose how Users sign in](docs/how-to/configure-sign-in.md).
- The sign-in and two-step verification pages no longer name the application by default. Turn it on under **Appearance** → **Name the application on the sign-in page**. `showSignInTarget` at `PUT /api/branding` now defaults to `false`, so scripts that want the application shown must send `true`. The consent screen always names it.

### Fixed

- The quick start on the website and in the README did not create the certificate of the mail catcher, so Authora stopped at startup.
- The page of an application in the admin interface, and the tutorial, said that Users are asked for consent on every sign-in. They are asked the first time, and again only for Scopes they have not approved yet.
- When the shutdown timeout passed while Authora was stopping, an email in progress was sometimes not cancelled, and the log showed an `ObjectDisposedException`.

### Removed

- The User state `Inactive`, which no User ever had. `GET /api/users?state=Inactive` now answers `400`.
- The container image `authora-migrator`, replaced by the command `migrate`.
- Custom Roles and the Permissions of the admin API, with the page **Roles** in the admin interface and Roles of Groups. The API no longer has `/api/roles`, `/api/permissions`, `/api/users/{id}/roles`, `/api/users/{id}/permissions` and `/api/groups/{id}/roles`. `GET /api/me` has `role` instead of `roles` and `permissions`, `GET /api/groups/{id}` no longer has `roles`, and the data export has `adminRole` in `profile` instead of `roles`. The log events 2001 – 2005, 7001, 7002, 10004, 10005 and 13001 are gone, and refused requests are no longer audited.
- Webhooks for audit events, with their page in the admin interface, the endpoints under `/api/webhooks`, the metric `authora.webhook.deliveries` and the log events 8011 and 27001 – 27106. To copy the audit log to another system, [export it](docs/how-to/verify-the-audit-log.md#archive-an-export) regularly with `GET /api/audit-events/export`.
- The editor for email texts, with its page **Emails** in the admin interface, the endpoints under `/api/email-templates`, the test email (also as the `purpose` `test` of the metric `authora.email.sent`) and the log events 30001 – 30003. Emails still show your logo or product name and accent color.
- User attributes, with their page in the admin interface, **More information** on the account page, the endpoints under `/api/user-attributes` and the log events 3101 – 3103. The API no longer has `attributes` at Users and Consents or `releasedAttributes` at Scopes, and the data export no longer has `attributes` in `profile`. The consent screen lists only Scopes.
- Approval of self-registered Users by an administrator. Registration is on or off, still confirmed by email. The API no longer has `POST /api/users/{id}/approve`, the User state `PendingApproval` and `requireApproval` in the registration policy; the email about the approval (the `purpose` `account_approved` of the metric `authora.email.sent`) and the log events 29007 and 29008 are gone too.
- The layouts **Card** and **Split** and the background image of the sign-in, consent and sign-out pages, with the endpoints under `/api/branding/background`, the address `/branding/background` and the log events 23004 and 23005. The API no longer returns `layout`, `backgroundContentType` and `backgroundUrl` at `GET /api/branding`, and ignores `layout` at `PUT /api/branding`.
- Publishing signing keys from files, with the setting `Authora:Oidc:AdditionalKeyPaths` and the log event 25016. Authora generates and rotates all its keys itself. `GET /api/signing-keys` no longer returns `source` and the state `Published`.
- The choice of greys and corners on the page **Appearance**. The API no longer returns `neutralTone` and `cornerStyle` at `GET /api/branding`, and ignores them at `PUT /api/branding`.
- The code by email *after* the password. It looked like two-step verification, but whoever reads the mailbox can also reset the password. Signing in with a code *instead of* a password stays. The API no longer has `emailCodeAfterPassword` in the sign-in policy.
- 41 settings that hardly anyone changes. Their previous defaults are now fixed, see [Fixed values](docs/reference/configuration.md#fixed-values):
  - `Authora:OAuth`: `AuthorizationCodeLifetime`, `CorsOriginsCacheDuration`
  - `Authora:Oidc`: `IdTokenLifetime`, `KeyReloadInterval` and everything under `AutomaticKeys`
  - `Authora:ExternalSignIn:Timeout` and `Authora:Email:Timeout`
  - `Authora:SignIn`: `PendingSignInLifetime`, `RecentAuthenticationWindow`, `EmailCodeLifetime`, `MaxEmailCodesPerHour`
  - `Authora:RateLimiting`: `PasswordResetPermitsPerMinute`, `EmailVerificationPermitsPerMinute`, `RegistrationPermitsPerMinute`, `AuditExportPermitsPerMinute`, `DataExportPermitsPerMinute`
  - `Authora:PasswordReset`, `Authora:Registration` and `Authora:EmailVerification`: `LinkLifetime`, `MaxEmailsPerHour`; `Authora:Invitations:LinkLifetime`
  - `Authora:Passwords:BreachCheck`: everything except `Enabled`
  - `Authora:Cleanup`: `Interval`, `BatchSize`; `Authora:Audit`: `SealInterval`, `BatchSize`
  - `Authora:Telemetry`: everything except `Enabled`
  - `Authora:Bootstrap:Administrator`: `FirstName`, `LastName`
- DPoP ([RFC 9449](https://www.rfc-editor.org/rfc/rfc9449)), pushed authorization requests ([RFC 9126](https://www.rfc-editor.org/rfc/rfc9126)) and back-channel logout (OpenID Connect Back-Channel Logout 1.0). Signing out still revokes the tokens issued in the Session, but applications are no longer told. Gone are:
  - the endpoint `POST /oauth/par`; `request_uri` at `/oauth/authorize` is now always rejected with `request_uri_not_supported`, and the error `invalid_request_uri` is gone
  - the `DPoP` header and authorization scheme at the token endpoint, UserInfo and the admin API, `dpop_jkt`, `cnf` in introspection responses and JWT Access Tokens, `token_type: DPoP`, server nonces (`DPoP-Nonce`, `use_dpop_nonce`) and the error `invalid_dpop_proof`; `DPoP` is no longer an allowed CORS header
  - the discovery members `pushed_authorization_request_endpoint`, `require_pushed_authorization_requests`, `dpop_signing_alg_values_supported`, `backchannel_logout_supported` and `backchannel_logout_session_supported`
  - the members `requiresPushedAuthorizationRequests`, `requiresDpop`, `backchannelLogoutUri` and `backchannelLogoutSessionRequired` of Clients in the admin API and the admin interface; the Details of the audit events `client.updated` and `client.token-issued` no longer name them or the token type
  - the settings `Authora:OAuth:RequirePushedAuthorizationRequests`, `PushedAuthorizationRequestLifetime`, everything under `Authora:Dpop` and `Authora:BackchannelLogout`
  - the metric `authora.backchannel_logout.deliveries`, the tag `dpop` of `authora.tokens.issued`, the values `par` of `endpoint` and `dpop_proof` of `kind`, and the span `BackchannelLogoutDelivery`
  - the audit events `oauth.dpop-proof-replayed` and `client.backchannel-logout-failed`, and the log events 6021 – 6023, 8007, 8008, 18011 – 18015 and 22001 – 22006; 18001 no longer counts notifications
  - the Back-Channel Logout OP plan of the conformance workflow

  The admin interface now signs in with a plain authorization request with PKCE.
- The export of logs with OTLP. The console logs stay.

## [0.7.0] - 2026-12-15

### Upgrading

- **The signing key is no longer a file; Authora does not start while `Authora:Oidc:SigningKeyPath` is set.** Remove `SigningKeyPath` and `KeyManagement`, and list the old key file in `Authora:Oidc:AdditionalKeyPaths` until the tokens it signed have expired. See [Switch from a key file](https://github.com/DuttonAlan/Authora/blob/v0.7.0/docs/how-to/rotate-signing-keys.md#switch-from-a-key-file).
- **`Authora:DataProtection:KeysPath` is required outside `Development`.** The container image sets it to `/var/lib/authora/keys`; mount a volume there and back it up, because these keys encrypt the signing keys.
- **Stop all instances before you apply the eleven new migrations** (see [Upgrade Authora](docs/how-to/upgrade-authora.md)). Version 0.6.0 does not work with the new schema.
- **`users.update` now also covers User attributes**, which applications get as claims. Check who holds it, e.g. a helpdesk Role, before you define attributes.
- Pages and emails follow the language of the browser or User, so German ones can appear. Set `Authora:Localization:Languages` to `["en"]` to keep everything English.
- Self-registration and account deletion by Users are off after the upgrade. In new installations, account deletion is on.
- Sessions now store the IP address, browser and operating system of the sign-in; mention it in your privacy notice. See [Security model](docs/explanation/security-model.md#users-see-where-they-are-signed-in).
- Users can have the new state `PendingApproval`; clients of `GET /api/users` that switch on `state` should expect it.
- New Permissions for registration, email templates and User attributes are given to the `admin` Role.

### Added

- Self-registration, confirmed by email and optionally approved by an administrator. See [Allow self-registration](docs/how-to/allow-self-registration.md).
- Customizable email templates with placeholders, a live preview and a test email ([#123](https://github.com/DuttonAlan/Authora/issues/123)). See [Customize the emails](https://github.com/DuttonAlan/Authora/blob/v0.7.0/docs/how-to/customize-the-emails.md).
- Sign-in, consent, sign-out and account pages and emails in English and German ([#124](https://github.com/DuttonAlan/Authora/issues/124)). See [Languages](docs/reference/configuration.md#languages).
- Users see the devices they are signed in on and can sign them out; administrators can do the same for a User ([#125](https://github.com/DuttonAlan/Authora/issues/125)).
- Users can download their data and, if allowed, delete their account ([#126](https://github.com/DuttonAlan/Authora/issues/126)). See [Answer data protection requests](docs/how-to/manage-users-and-access.md#answer-data-protection-requests).
- Custom User attributes such as `department`, released as claims through Scopes ([#127](https://github.com/DuttonAlan/Authora/issues/127)). See [Store more about Users](docs/how-to/manage-users-and-access.md#store-more-about-users).
- Check of new passwords against known data breaches with Have I Been Pwned or a mirror of it, off by default ([#128](https://github.com/DuttonAlan/Authora/issues/128)). See [Breached passwords](docs/reference/configuration.md#breached-passwords).

### Changed

- Authora always generates and rotates its signing keys itself.
- `POST /api/users/{id}/activate` and `/deactivate` return `409` for a User who waits for approval.
- First and last names with control characters such as line breaks are refused (`400`); names from identity providers have them replaced.
- Emails show the logo or product name and the accent color of the Branding, and the sign-in code on a line of its own.
- New Authora logo and a redesigned website.

### Removed

- The settings `Authora:Oidc:SigningKeyPath` and `Authora:Oidc:KeyManagement`, the audit event `system.signing-keys-changed`, the log events 9001 – 9005 and 24001, and the member `keyManagement` of `GET /api/signing-keys`.
- The design **Box** and the grid background, with the members `design` and `backgroundPattern` of `/api/branding`. Installations that used them return to the default design on a plain background.
- The settings `Authora:Bootstrap:Client:Name` and `Authora:Bootstrap:Client:RedirectUris`, and log event 7005. Register the Client in the admin interface instead, see [Call the admin API](docs/how-to/call-the-admin-api.md). Existing Clients keep working.
- The tool `tools/audit-export-verify`. The [format of the hash](docs/reference/audit-events.md#how-the-hash-is-computed) is now documented, and `GET /api/audit-events/verification` can check the log against the chain head of an export.
- The second OpenAPI document at `/openapi/v1.json`, only served in `Development`. Swagger UI stays at `/swagger`.

### Fixed

- Error messages on the account pages no longer end with the name of the invalid parameter.
- Links to the website, also "Powered by Authora" on the sign-in and account pages, point to https://getauthora.dev/.

### Security

- .NET packages updated to 10.0.16 for the denial-of-service advisories GHSA-jhxf-6qff-p2jg (`Microsoft.Bcl.Cryptography`) and GHSA-47j5-f64q-w7xc (`Microsoft.Extensions.Identity.Core`).

## [0.6.0] - 2026-12-09

### Upgrading

- **Administrators now need a second factor** (`Authora:Mfa:RequireForAdministrators` is on by default); admin API scripts get `403` until their token comes from a sign-in with two factors. Set it to `false` to keep the old behaviour.
- Apply the six new migrations (see [Upgrade Authora](docs/how-to/upgrade-authora.md)). Existing setups keep their behaviour.
- New Permissions for signing keys, audit export, webhooks and the sign-in policy are given to the `admin` Role.
- Introspection has its own rate limit, `Authora:RateLimiting:IntrospectionPermitsPerMinute`.
- Give containers more than 30 seconds to stop (e.g. `stop_grace_period: 40s`), so queued emails are sent.

### Added

- Automatic generation and rotation of signing keys ([#59](https://github.com/DuttonAlan/Authora/issues/59)). See [Let Authora rotate keys](docs/how-to/rotate-signing-keys.md).
- Audit log export with offline verification, and webhooks for audit events ([#61](https://github.com/DuttonAlan/Authora/issues/61)). See [Stream audit events](https://github.com/DuttonAlan/Authora/blob/v0.7.0/docs/how-to/stream-audit-events.md).
- Metrics and traces through OpenTelemetry, off by default ([#60](https://github.com/DuttonAlan/Authora/issues/60)). See [Monitor Authora](docs/how-to/monitor-authora.md).
- Running several instances behind a load balancer ([#62](https://github.com/DuttonAlan/Authora/issues/62)). See [Run several instances](docs/how-to/run-several-instances.md).
- A sign-in policy: password, code by email, passkey alone, or several of them. See [Choose how Users sign in](docs/how-to/configure-sign-in.md).
- Invitations by email, recovery codes for passkey-only Users, and the command `recover-admin` for a locked-out sole administrator.
- A second design, **Box**, a grid background and a reworked Appearance page.

### Changed

- Users without a password can change their email address.
- Rarely used Client settings are grouped under **Advanced** in the admin interface.
- Releases are published only after the tests, the conformance suite and an upgrade test passed.
- The website is updated with each release, so it describes the latest release instead of unreleased changes.

### Security

- Strangers can no longer lock Users out of browsers they signed in with before.
- New passwords must not be among the 10,000 most common ones.
- The rate limits count an IPv6 /64 network as one client.
- Only administrators can give out `clients.manage-first-party`.
- Adding an authenticator app to an account with another second factor needs a step-up.

### Fixed

- Failed or aborted token refreshes no longer use up the Refresh Token.
- Email links stay valid if saving fails because the User changed at the same moment.
- Too many OAuth form parameters and U+0000 in admin API requests no longer return `500`.
- The restore guide restores into an empty database. See [Back up and restore](docs/how-to/back-up-and-restore.md#restore).
- The local `docker-compose.yml` stack starts again with PostgreSQL 18 (remove old volumes with `docker compose down -v`).
- Smaller fixes to the audit log verification, signing key events and the admin interface.

## [0.5.0] - 2026-12-05

### Upgrading

- Apply the eight new migrations `AudienceRestrictedAccessTokens`, `JwtAccessTokens`, `ApiRolesAndReleasedGroups`, `PushedAuthorizationRequests`, `SenderConstrainedTokensWithDpop`, `Branding`, `BrandingLayoutAndClientPresentation` and `BrandingVisibility` (see [Upgrade Authora](docs/how-to/upgrade-authora.md)). Existing Clients keep their behaviour: opaque Access Tokens, no PAR, no DPoP, no released Groups and the default appearance.
- **Introspection now checks the audience** (see *Changed*). Access Tokens issued before the upgrade have no audience: only their own Client can introspect them, and the admin API and UserInfo reject them, so for up to their lifetime (one hour by default) APIs may reject requests until applications refresh. The admin interface refreshes on its own.
- **Authora refuses to start if a regular Scope named `groups` exists**, because `groups` is now a System Scope: delete it through the admin API of the previous version first.
- **Identity providers and Back-Channel Logout URIs at private addresses stop working** (see *Security*): set `Authora:ExternalSignIn:AllowPrivateNetworks` or `Authora:BackchannelLogout:AllowPrivateNetworks` for those inside your network, or if Authora reaches the internet through a proxy with a private address.
- Discovery now lists `pushed_authorization_request_endpoint` and `dpop_signing_alg_values_supported`. Libraries that use these when available (e.g. ASP.NET Core 9 and later for PAR) start using them; an API that validates DPoP-bound tokens itself must accept the `DPoP` scheme.
- If an API switches to JWT Access Tokens, keep a replaced signing key in the JWKS for at least its maximum JWT Access Token lifetime, see [Rotate signing keys](docs/how-to/rotate-signing-keys.md). With `Authora:Dpop:RequireNonce`, all instances must share the Data Protection keys.
- The new Permissions `branding.read`, `branding.update`, `users.assign-api-roles` and `groups.assign-api-roles` are created at startup and given to the `admin` Role.
- Users signed in to a Client with *Require MFA* without a second factor are signed out of that Client at its next refresh.

New endpoints, settings, audit events and log events are listed in the [OAuth endpoints](docs/reference/oauth-endpoints.md), [admin API](docs/reference/admin-api.md), [configuration](docs/reference/configuration.md), [audit events](docs/reference/audit-events.md) and [log events](docs/reference/log-events.md) references.

### Added

- Audience-restricted Access Tokens ([RFC 8707](https://www.rfc-editor.org/rfc/rfc8707)): a Confidential Client with a Resource Identifier is an API, and `resource` at `/oauth/authorize` and `/oauth/token` names the APIs a token is meant for, with downscoping and the error `invalid_target`. Authora itself is the resource `{Issuer}/api`. See [Protect an API](docs/how-to/protect-an-api.md#4-give-the-api-a-resource-identifier).
- Optional JWT Access Tokens ([RFC 9068](https://www.rfc-editor.org/rfc/rfc9068)) per API, signed with the ID Token key and with a capped lifetime (default 15 minutes); revocation and introspection keep working. See [Validate JWT Access Tokens](docs/how-to/validate-jwt-access-tokens.md).
- API Roles and released Groups as token claims: APIs define their own Roles, assigned to Users and Groups and released as `roles` only to that API; Groups marked *Released to applications* appear in the claim `groups` for Clients with the new System Scope `groups`. Authora's own Roles and Permissions are never released. See [the access model](docs/explanation/access-model.md#api-roles-and-released-groups-authorization-for-applications).
- Pushed authorization requests ([RFC 9126](https://www.rfc-editor.org/rfc/rfc9126)) at `POST /oauth/par`, optional by default and required per Client or for all Clients.
- Sender-constrained tokens with DPoP ([RFC 9449](https://www.rfc-editor.org/rfc/rfc9449)): proofs bind Access Tokens, the Refresh Tokens of Public Clients and Authorization Codes to the Client's key; optional by default, required per Client. UserInfo and the admin API accept `Authorization: DPoP`. See [Bind tokens with DPoP](docs/how-to/bind-tokens-with-dpop.md).
- **Branding** (Settings › Appearance, `/api/branding`): product name, logo, accent color, greys, corners, light or dark, layout (centered, card or split), background image and footer links for the sign-in, consent and account pages, with a live preview. See [Customize the sign-in pages](docs/how-to/customize-the-sign-in-pages.md).
- Applications can have a logo, homepage, privacy policy and terms of service (RFC 7591 `logo_uri`, `client_uri`, `policy_uri`, `tos_uri`), shown on the sign-in, two-step verification and consent pages, which name the application the User signs in to (can be turned off).
- Users change their name at `/account` and their Email at `/account/email`; the new address must be verified and the old one is notified.
- An analytics overview in the admin interface (sign-ins, failed sign-ins, client tokens and new Users over 7, 14 or 30 days), backed by `GET /api/audit-events/activity`.

### Changed

- Introspection reports an Access Token as active only to its own Client and the Clients in its audience; the admin API and UserInfo accept only tokens with `{Issuer}/api` in their audience.
- New look for the sign-in, consent and account pages, and a calmer admin interface that matches them and follows the Branding. The account pages get a dashboard layout with *Account*, *Security* (formerly *Account and security*) and *Connected apps*; administrators change their own password there.
- The admin interface creates items in dialogs, lists can be searched and filtered, and detail pages link back to their list. It signs in through a pushed authorization request.
- For contributors: the admin interface moved to its own project `src/Authora.AdminUi`; its address and published files are unchanged.
- More details in the audit events `client.updated`, `client.token-issued` and `group.updated` and the log events 6002, 6003 and 6014.

### Security

- `identity-providers.manage` could be turned into other Permissions through the default Groups of a provider. Choosing a default Group is now checked like adding a member.
- `identity-providers.manage` could take over linked Users by changing a provider's Issuer. While accounts are linked, only administrators can change it.
- *Require MFA* on a Client did not stop Grants issued before it from refreshing. They are now revoked at their next refresh.
- Requests to Back-Channel Logout URIs and identity providers could reach Authora's own network, e.g. a cloud metadata service. Non-public addresses are now refused, also after a DNS change, unless allowed by the new settings.

## [0.4.0] - 2026-11-24

### Upgrading

- Stop all instances before applying the three new migrations `BackchannelLogout`, `ExternalIdentityProviders` and `AccountLinking` (see [Upgrade Authora](docs/how-to/upgrade-authora.md)). Sessions started before the upgrade end; Users sign in again.
- **Signing out now revokes tokens** (see *Changed*): applications that kept using their Refresh Token after the User signed out of Authora have to send the User through Authora again. Grants from before the upgrade are not tied to a Session and are not revoked by a sign-out.
- The Data Protection keys now also encrypt the Client Secrets of external identity providers: keep persisting them (`Authora:DataProtection:KeysPath`) and include them in your backups, or every identity provider fails until its Client Secret is set again. See [Persist Data Protection keys](docs/how-to/persist-data-protection-keys.md).
- Instances now send HTTPS requests to the Back-Channel Logout URIs of Clients and to the identity providers you add (discovery, keys, token endpoint): allow that outgoing traffic, and make sure the certificates of the Back-Channel Logout URIs are trusted on the host.

New pages, endpoints, settings, audit events and log events are listed in the [OpenID Connect](docs/reference/openid-connect.md), [admin API](docs/reference/admin-api.md), [configuration](docs/reference/configuration.md), [audit events](docs/reference/audit-events.md) and [log events](docs/reference/log-events.md) references.

### Added

- Back-channel logout ([OpenID Connect Back-Channel Logout 1.0](https://openid.net/specs/openid-connect-backchannel-1_0.html)): Clients with a Back-Channel Logout URI receive a signed Logout Token when a Session in which they got tokens is ended, sent from a database outbox with retries. ID Tokens contain `sid`. See [Receive back-channel logout](docs/how-to/receive-back-channel-logout.md).
- Sign-in through external OpenID Connect identity providers, generic or with a preset for Google, managed in the admin API and interface (new Permissions `identity-providers.read` and `identity-providers.manage`). The provider is a first factor: Users with a second factor still complete it, and Clients see `fed` in `amr`. Signed-in Users link and unlink accounts at `/account/security/external-accounts`. See [Sign in with Google](docs/how-to/sign-in-with-google.md) and [Add an external identity provider](docs/how-to/add-an-external-identity-provider.md).
- Account linking and just-in-time provisioning: an account at a provider with the verified Email of a User is linked only after the person signs in to that User with its existing methods; a matching Email alone never links. Providers can let people sign up (off by default), optionally only from allowed Email domains, and add new Users to default Groups. See [Let people sign up](docs/how-to/add-an-external-identity-provider.md#let-people-sign-up).
- Users without a password, who sign in through a provider and can set a password at `/account/password`; `hasPassword` in the admin API's Users.
- Admin API and interface: see and remove a User's linked accounts.
- The conformance workflow also runs the OpenID Foundation's Back-Channel Logout OP test plan.

### Changed

- Ending a Session on purpose (signing out at `/account/logout` or `/oauth/logout`, password change and reset, removing a second factor, and the admin API's revoke sessions, deactivate, delete, set password, reset MFA and remove passkey) revokes the Grants approved in it, with their Access and Refresh Tokens, for every Client.
- The token endpoint holds a lock on the Session while it creates a Grant from a code, so a sign-out at the same time cannot miss the new Grant.
- The password hash of a deleted User is now removed (`null`) instead of replaced by a placeholder.

## [0.3.0] - 2026-11-23

### Upgrading

- Stop all instances before applying the five new migrations `TwoStepSignIn`, `SessionTokenConcurrency`, `MultiFactorAuthentication`, `MfaRequirements` and `Passkeys` (see [Upgrade Authora](docs/how-to/upgrade-authora.md)). Sessions started before the upgrade end; Users sign in again.
- The Data Protection keys now also encrypt the secrets of authenticator apps: persist them (`Authora:DataProtection:KeysPath`) and include them in your backups, or every authenticator app stops working when they are lost. See [Persist Data Protection keys](docs/how-to/persist-data-protection-keys.md).
- Passkeys are bound to the host of `Authora:OAuth:Issuer`: settle on the final host before Users add them.
- Grants from before the upgrade count as a sign-in with the password only; if you turn on `Authora:Mfa:RequireForAdministrators`, administrators sign in again.

New pages, endpoints, settings, audit events and log events are listed in the [OpenID Connect](docs/reference/openid-connect.md), [admin API](docs/reference/admin-api.md), [configuration](docs/reference/configuration.md), [audit events](docs/reference/audit-events.md) and [log events](docs/reference/log-events.md) references.

### Added

- Two-step sign-in: Users who have set up a second factor complete it at `/account/second-factor` after the password. Wrong second factors count towards the lockout. Users manage their sign-in methods at `/account/security`.
- Multi-factor authentication with an authenticator app (TOTP, RFC 6238) and 10 single-use recovery codes, set up with a QR code at `/account/security/authenticator` (see [Require multi-factor authentication](docs/how-to/require-multi-factor-authentication.md)).
- Passkeys (WebAuthn Level 2) as a phishing-resistant second factor, registered and managed at `/account/security/passkeys`.
- Step-up at `/account/step-up`, for a Session that needs a stronger authentication than it has.
- `amr` (RFC 8176) and `acr` in ID Tokens, with `auth_time` reflecting the latest authentication, and `acr_values` in authorization requests, which steps the Session up when the User can reach the requested level.
- Client setting *Require MFA*: Users step up or set up an authenticator app before the Client gets a code.
- Setting `Authora:Mfa:RequireForAdministrators` (off by default): Users who hold a Permission must use a second factor, and the admin API rejects their Access Tokens from sign-ins with the password only (`insufficient_user_authentication`, RFC 9470).
- Admin API and interface: see a User's authenticator app, recovery codes and passkeys, reset them all or remove a single passkey (new Permission `users.reset-mfa`).
- Signed-in Users whose Email is not verified request a new verification link at `/account/email-verification`.

### Changed

- Deleting a User also deletes their authenticator app, recovery codes and passkeys.
- The pages that use passkeys load the static module `/js/passkeys.js` and allow `script-src 'self'` and `connect-src 'self'`; inline scripts stay forbidden.

## [0.2.0] - 2026-11-21

### Upgrading

- Stop all instances before applying the nine new migrations `OptionalPkce`, `PostLogoutRedirectUris`, `ClientCredentialsGrants`, `BindAuthorizationCodeToSession`, `EmailTokens`, `RememberedConsent`, `BindAuthorizationCodeToConsent`, `BindEmailTokensToSecurityStamp` and `AddUserEmailVerification` (see [Upgrade Authora](docs/how-to/upgrade-authora.md)).
- Authorization Codes issued before the upgrade can no longer be exchanged.
- Existing Users start with an unverified email address.
- `/oauth/introspect` is now rate limited. Resource servers that introspect every request may need a cache or a higher `Authora:RateLimiting:TokenPermitsPerMinute`.
- The production checks at startup now apply in every environment except `Development`, also in `Testing`.

New endpoints, settings, audit events and log events are listed in the [OAuth endpoints](docs/reference/oauth-endpoints.md), [admin API](docs/reference/admin-api.md), [configuration](docs/reference/configuration.md), [audit events](docs/reference/audit-events.md) and [log events](docs/reference/log-events.md) references.

### Added

- RP-initiated logout ([OpenID Connect RP-Initiated Logout 1.0](https://openid.net/specs/openid-connect-rpinitiated-1_0.html)) at `/oauth/logout`, with Post-logout Redirect URIs registered per Client.
- Client Credentials grant for machine-to-machine access, opt-in per Confidential Client.
- Email delivery through SMTP (`Authora:Email`), off until `Authora:Email:Host` is set. Docker Compose includes the mail catcher Mailpit at <http://localhost:8025>.
- Self-service password change at `/account/password`. It revokes the User's other Sessions and all of their Grants.
- Self-service password reset by email at `/account/forgot-password`, without revealing whether an account exists. Administrators can also send reset links. A reset revokes all Sessions and tokens of the User.
- Email verification: `email_verified` now reflects whether the User confirmed their address with the link sent when the User is created or the Email changes. Administrators can send a new link or mark an address as verified.
- Remembered consent for third-party Clients: Users are asked again only for Scopes they have not approved, and see and withdraw their Consents at `/account/consents`. Withdrawing a Consent revokes the Client's tokens for that User.
- PKCE can be made optional for a single Confidential Client, for OpenID Connect libraries that do not send it. It stays required by default, for Public Clients and for first-party Clients.
- Authorization requests sent as a form with `POST /oauth/authorize`.
- Admin interface: verify the audit log's hash chain.
- The OpenID Foundation conformance suite's Basic OP and RP-Initiated Logout OP test plans run on every pull request (see [Run the conformance tests](docs/how-to/run-the-conformance-tests.md)).
- Documentation website at <https://getauthora.dev/>.

### Changed

- Redesigned admin interface: grouped sidebar, a start page with recent failures and activity, the audit log drawn as its hash chain, confirmation dialogs for destructive actions, keyboard-reachable table rows, and light and dark appearance. It shows the reason of a `403` from the API.
- Redesigned website homepage.
- An `id_token_hint` must have the header `typ: JWT`, as all ID Tokens Authora issues do.

### Security

- Delegated admin Permissions could be turned into administrator rights, e.g. by assigning `admin` to oneself or setting an administrator's password. Now nobody grants more than they hold, and only administrators act on administrators; violations return `403` and are audited (see [Admin API](docs/reference/admin-api.md#nobody-grants-more-than-they-hold)). `clients.manage-first-party` is now documented as equivalent to `admin`.
- `/oauth/introspect` had no rate limit, so Client Secrets could be guessed there. It now shares the limit of `/oauth/token` and `/oauth/revoke`.
- An Authorization Code issued just before the User signed out could still be exchanged. Codes are now bound to their Session.
- Startup in an environment named `Testing` skipped the production checks, so insecure settings were accepted.

### Fixed

- Website: diagrams failed to render or clipped their labels.

## [0.1.0] - 2026-11-02

First public version.

### Added

- OAuth 2.1 authorization server: Authorization Code grant with mandatory PKCE (`S256`), rotating Refresh Tokens with reuse detection, revocation (RFC 7009), introspection (RFC 7662), `iss` in authorization responses (RFC 9207).
- OpenID Connect provider: discovery, ID Tokens (`RS256`), JWKS, UserInfo, Scopes `openid`, `profile` and `email`, `nonce`, `prompt` and `max_age`.
- Signing keys from PEM files, reloaded without a restart for key rotation.
- Password sign-in with Sessions, lockout and rate limits; consent screen for third-party Clients; first-party Clients.
- Users, Groups, Roles and Permissions for administering Authora; Scopes and Clients with Redirect URIs, allowed and served Scopes, and expiring Secrets.
- Admin API and admin interface with a backend for frontend that keeps tokens out of the browser.
- Audit log with a tamper-evident hash chain and verification endpoint.
- Startup checks that refuse insecure production settings; security headers; health checks; cleanup of expired data.
- Container images for the server and the database migrations, and a Docker Compose setup for local evaluation.
- Documentation following Diátaxis: tutorials, how-to guides, reference and explanation.

[Unreleased]: https://github.com/DuttonAlan/Authora/compare/v0.7.0...HEAD
[0.7.0]: https://github.com/DuttonAlan/Authora/compare/v0.6.0...v0.7.0
[0.6.0]: https://github.com/DuttonAlan/Authora/compare/v0.5.0...v0.6.0
[0.5.0]: https://github.com/DuttonAlan/Authora/compare/v0.4.0...v0.5.0
[0.4.0]: https://github.com/DuttonAlan/Authora/compare/v0.3.0...v0.4.0
[0.3.0]: https://github.com/DuttonAlan/Authora/compare/v0.2.0...v0.3.0
[0.2.0]: https://github.com/DuttonAlan/Authora/compare/v0.1.0...v0.2.0
[0.1.0]: https://github.com/DuttonAlan/Authora/releases/tag/v0.1.0
