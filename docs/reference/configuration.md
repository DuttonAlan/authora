# Configuration

Authora reads its settings from `appsettings.json`, `appsettings.{Environment}.json`, environment variables and command-line arguments, in this order; later sources win.

- **Environment variables** use `__` instead of `:`, e.g. `Authora__OAuth__Issuer`. List items get an index: `Authora__Localization__Languages__0`.
- **Durations** use the format `[d.]hh:mm:ss`, e.g. `00:15:00` for 15 minutes or `90.00:00:00` for 90 days. A plain number is read as days (`15` is 15 days), and the upper limits make startup fail on that mistake.
- **Validation:** Authora checks every setting at startup and refuses to start with an invalid one, naming the setting.

## Required settings

| Setting | Description |
|---|---|
| `ConnectionStrings:Database` | PostgreSQL connection string, e.g. `Host=db;Database=authora;Username=authora_app;Password=…`. |
| `Authora:OAuth:Issuer` | The public URL of Authora, e.g. `https://auth.example.com`. HTTPS; HTTP only for loopback hosts in `Development`. No query, no fragment, no trailing `/`. All endpoint URLs and the `iss` claim are built from it. Use a dedicated host without a path: Authora serves its endpoints at the root, so a path prefix is not supported. Its host is the WebAuthn relying party Id: passkeys stop working when it changes. |
| `Authora:DataProtection:KeysPath` | Directory for the keys that encrypt the signing keys and other secrets, see [Data Protection](#data-protection). Not required in `Development`. The container image sets it; mount a volume there. |
| `AllowedHosts` | Host names Authora answers to, separated by `;`, e.g. `auth.example.com`. Outside `Development`, it must be set and must not contain `*`. |

## Database

The connection string is under [Required settings](#required-settings).

| Setting | Default | Limits | Description |
|---|---|---|---|
| `Authora:Database:MigrateAtStartup` | `false` | | Whether Authora applies pending migrations when it starts. The database user must then own the schema. With `false`, apply them before you start a new version, see [Apply database migrations and upgrade](../how-to/upgrade-authora.md). |

## OAuth

| Setting | Default | Limits | Description |
|---|---|---|---|
| `Authora:OAuth:AllowHttpResourceIdentifiers` | `false` | `false` outside `Development` | Whether the Resource Identifiers of APIs may use plain HTTP, e.g. `http://localhost:5000`. `appsettings.Development.json` sets it to `true` for local APIs. Authora does not start with `true` in any other environment. |
| `Authora:OAuth:GrantLifetime` | `90.00:00:00` | at most 365 days | Absolute lifetime of a Grant, counted from the code exchange. No token of the Grant expires later, so rotating Refresh Tokens cannot keep it alive; afterwards the User has to approve the Client again. |
| `Authora:OAuth:RequirePushedAuthorizationRequests` | `false` | | Whether every Client must push its authorization requests to `POST /oauth/par` ([RFC 9126](https://www.rfc-editor.org/rfc/rfc9126)); a request to `/oauth/authorize` without `request_uri` is then rejected. Published as `require_pushed_authorization_requests` in the discovery document. Can also be required per Client, see [Pushed authorization requests](oauth-endpoints.md#pushed-authorization-requests). The admin interface always pushes its requests. |

Lifetimes of Access and Refresh Tokens are set per Client, in the admin interface or API: Access Tokens 3600 seconds by default (at most 1 day), Refresh Tokens 86400 seconds by default (at most 90 days, and always longer than the Access Token lifetime).

## Back-channel logout

How Logout Tokens are sent to the Back-Channel Logout URIs of Clients, see [Back-channel logout](openid-connect.md#back-channel-logout).

| Setting | Default | Limits | Description |
|---|---|---|---|
| `Authora:BackchannelLogout:AllowHttp` | `false` | `false` outside `Development` | Whether Back-Channel Logout URIs may use plain HTTP. `appsettings.Development.json` sets it to `true` for local Clients. Authora does not start with `true` in any other environment, because a Logout Token identifies the User. Checked again before each delivery: with `false`, notifications to an HTTP URI saved earlier are given up without being sent. |
| `Authora:BackchannelLogout:AllowPrivateNetworks` | `false` | | Whether Logout Tokens may be sent to loopback, private (RFC 1918, unique local), shared (RFC 6598), link-local and other non-public addresses. Off, so whoever manages Clients cannot make Authora send requests into its own network, e.g. to a cloud metadata service. Checked when connecting, on the addresses the host name resolves to; with an outbound proxy, on the proxy's address. A refused delivery is retried like any other failure. `appsettings.Development.json` sets it to `true` for local Clients; set it to `true` if Clients run inside your network. |

## External identity providers

How Authora talks to external OpenID Connect providers. The providers themselves are managed through the [admin API](admin-api.md#identity-providers). A sign-in through a provider must arrive back within 10 minutes (fixed).

| Setting | Default | Limits | Description |
|---|---|---|---|
| `Authora:ExternalSignIn:AllowHttp` | `false` | `false` outside `Development` | Whether providers may be reached over plain HTTP (Issuer, endpoints, key set). Authora does not start with `true` in any other environment, because the token request carries the Client Secret and the responses identify the User. |
| `Authora:ExternalSignIn:AllowPrivateNetworks` | `false` | | Whether providers may be reached at loopback, private (RFC 1918, unique local), shared (RFC 6598), link-local and other non-public addresses. Off, so whoever manages identity providers cannot make Authora send requests into its own network, e.g. to a cloud metadata service. Checked when connecting, on the addresses the host name resolves to; with an outbound proxy, on the proxy's address. `appsettings.Development.json` sets it to `true` for local providers; set it to `true` for a provider inside your network. |

## Sign-in and Sessions

| Setting | Default | Limits | Description |
|---|---|---|---|
| `Authora:SignIn:SessionIdleTimeout` | `02:00:00` | at most 24 hours | A Session ends after this time without use. Keep it longer than the Access Token lifetime of the admin interface's Client, or active administrators are asked for their password again. |
| `Authora:SignIn:SessionLifetime` | `12:00:00` | at most 7 days, not shorter than the idle timeout | A Session ends after this time regardless of use. |
| `Authora:SignIn:MaxFailedAttempts` | `5` | 1 to 100 | Failed sign-ins in a row that lock a User out. Counted separately for each browser in which the User signed in before, and together for all others, see [Sign-in](oauth-endpoints.md#sign-in). |
| `Authora:SignIn:LockoutDuration` | `00:15:00` | at most 1 hour | How long a User stays locked out. Kept short, because anyone who knows an Email can trigger a lockout. |

Which ways to sign in are on is set in the admin interface, not here, see [Choose how Users sign in](../how-to/configure-sign-in.md).

## Multi-factor authentication

| Setting | Default | Limits | Description |
|---|---|---|---|
| `Authora:Mfa:IssuerName` | `Authora` | 1 to 64 characters, no colon or control characters | The name authenticator apps show next to the User's Email, and the relying party name of passkeys, e.g. the name of your company. Changing it does not change the entries Users already added. |
| `Authora:Mfa:RequireForAdministrators` | `true` | – | Require multi-factor authentication for every User with an admin role, `Viewer` or `Administrator`. Such a User without a second factor sets up an authenticator app right after the password; an authorization request with `authora.admin` steps up a Session without one; and the admin API rejects their Access Tokens unless they come from a sign-in with two factors, also tokens of other Clients (`403`, `insufficient_user_authentication`). Only `appsettings.Development.json` and the Docker Compose file for local evaluation turn it off. |

The algorithm is fixed to what every authenticator app supports: TOTP with HMAC-SHA-1, 6 digits, 30-second steps, one step of clock drift either way; 10 recovery codes per set. The secrets are encrypted with the Data Protection keys below. See [Require multi-factor authentication](../how-to/require-multi-factor-authentication.md).

## Rate limits

Per client IP address (for IPv6 per /64 network, because one connection usually has a whole one; the data download per User) and **per instance**: the counters are kept in memory, so with several instances behind a load balancer a client gets up to *number of instances × limit* requests per minute. Limit at the load balancer or reverse proxy for a global limit, see [Run several instances](../how-to/run-several-instances.md#_3-set-the-rate-limits-at-the-proxy). Behind a reverse proxy, configure `Authora:ForwardedHeaders`, or all clients share one limit.

| Setting | Default | Limits | Description |
|---|---|---|---|
| `Authora:RateLimiting:SignInPermitsPerMinute` | `10` | 1 to 100000 | Sign-in attempts, codes by email at `/account/email-code`, second factors at `/account/second-factor`, password changes at `/account/password`, Email changes at `/account/email` and the submissions of `/account/security/authenticator`, `/account/security/authenticator/remove`, `/account/security/recovery-codes`, `/account/security/passkeys` and `/account/security/external-accounts` per minute, together. The same number, counted separately, limits every request (also `GET`) to `/account/external/…`, `/account/security/external-accounts/link/…` and `/account/security/external-accounts/complete`, which call the identity provider or record failures. |
| `Authora:RateLimiting:TokenPermitsPerMinute` | `300` | 1 to 100000 | Requests to `/oauth/token`, `/oauth/par`, `/oauth/revoke`, `/admin/signin`, `/admin/callback` and `/admin/session/refresh` per minute, together. |
| `Authora:RateLimiting:IntrospectionPermitsPerMinute` | `6000` | 1 to 100000 | Requests to `/oauth/introspect` per minute. Counted separately, so a busy API cannot block the sign-ins of an application on the same server. |

The other limits are fixed, see [Fixed values](#fixed-values). Requests over a limit get `429 Too Many Requests`.

## Reverse proxy

| Setting | Default | Limits | Description |
|---|---|---|---|
| `Authora:ForwardedHeaders:KnownProxies` | `[]` | valid IP addresses | Proxies whose `X-Forwarded-For` and `X-Forwarded-Proto` headers are trusted. |
| `Authora:ForwardedHeaders:KnownNetworks` | `[]` | CIDR, at most `/8` (IPv4) or `/7` (IPv6) broad, not containing `::ffff:0:0/96` | Networks whose forwarded headers are trusted. |
| `Authora:ForwardedHeaders:ForwardLimit` | `1` | 1 to 10 | Number of proxies in front of Authora. |

The forwarded headers are only read when one of the lists is set. See [Configure a reverse proxy](../how-to/configure-a-reverse-proxy.md).

## Data Protection

| Setting | Default | Description |
|---|---|---|
| `Authora:DataProtection:KeysPath` | not set | Directory for the keys that encrypt antiforgery tokens, admin interface cookies, the cookie of a sign-in through an external identity provider, the secrets of authenticator apps, the Client Secrets of identity providers and the private signing keys, shared by all instances. **Back it up**: without the keys, no authenticator app works any more, every identity provider needs its Client Secret set again, and the signing keys are replaced by a new key that every Client has to fetch from the JWKS. Required outside `Development`; there, keys are otherwise kept in the home directory of the user that runs Authora. The container image sets `/var/lib/authora/keys`. |
| `Authora:DataProtection:CertificatePath` | not set | PKCS#12 file (`.pfx`) with a certificate and its private key that encrypts the keys at rest. Requires `KeysPath`. |
| `Authora:DataProtection:CertificatePassword` | not set | Password of the certificate file. |

See [Persist Data Protection keys](../how-to/persist-data-protection-keys.md).

## Email

Authora sends email through an SMTP server, for links with one-time tokens such as password resets and address verification. Without `Authora:Email:Host`, email delivery is off, and so are the features that send email; Authora logs event 14002 at startup. Once the host is set, the other settings are checked at startup.

| Setting | Default | Limits | Description |
|---|---|---|---|
| `Authora:Email:Host` | not set | host name or IP address, without scheme or port | The SMTP server, e.g. `smtp.example.com`. Setting it turns email delivery on. |
| `Authora:Email:Port` | by `TlsMode`: `587`, `465` or `25` | 1 to 65535 | Port of the SMTP server. |
| `Authora:Email:TlsMode` | `StartTls` | `StartTls`, `Implicit`, `None` | `StartTls` connects in plain text and requires the server to upgrade with STARTTLS (submission, port 587). `Implicit` uses TLS from the start (port 465). `None` sends links and credentials unencrypted and is refused outside `Development`. |
| `Authora:Email:Username` | not set | set together with `Password` | User name for SMTP authentication. Without it, Authora sends without authentication. |
| `Authora:Email:Password` | not set | set together with `Username` | Password for SMTP authentication. Keep it in a secret store. |
| `Authora:Email:SenderAddress` | not set | required when `Host` is set; one address without display name | The `From` address, e.g. `no-reply@example.com`. Also gives the domain of the `Message-ID`. |
| `Authora:Email:SenderName` | `Authora` | 1 to 100 characters, no line breaks | The display name of the sender. |
| `Authora:Email:TrustedCertificatePath` | not set | PEM or DER certificate file; requires `StartTls` or `Implicit` | A certificate trusted as the only root for the SMTP server's certificate, e.g. a private CA or a self-signed certificate. Without it, the system's trusted CAs apply. Either way, the host name is checked, and the server's certificate must be valid for server authentication (an Extended Key Usage that allows only e.g. client authentication is rejected). Relative paths are resolved against the content root. Startup fails if the file cannot be loaded. |

The certificate of the SMTP server is always validated; there is no setting to turn that off. Every email has a plain-text and an HTML version.

## Languages

The sign-in, consent, sign-out and account pages and the emails are shown in English or German. A page takes the first offered language of: the `ui_locales` of the authorization or logout request, the language the signed-in User chose at `/account`, the browser's `Accept-Language`, and `DefaultLanguage`. An email takes the recipient's chosen language, for a registration the language of the registration page, otherwise `DefaultLanguage`. The admin interface and the APIs stay English.

| Setting | Default | Limits | Description |
|---|---|---|---|
| `Authora:Localization:Languages` | empty: `en`, `de` | `en`, `de`, each once | The offered languages, published as `ui_locales_supported`. A language Authora has no translation for is refused at startup. |
| `Authora:Localization:DefaultLanguage` | `en` | one of the offered languages | The language when nothing asks for an offered one. |

## Breached passwords

New passwords can be checked against known data breaches with the range API of Have I Been Pwned [*Pwned Passwords*](https://haveibeenpwned.com/Passwords), in addition to the rules that always apply (12 to 128 characters, not one of the 10,000 most common passwords). The check runs wherever a password is chosen: at registration, invitation, password reset, `/account/password`, `POST /api/users` and `PUT /api/users/{id}/password`. It does not run for existing passwords at sign-in or for `Authora:Bootstrap:Administrator:Password`. Only the first 5 hex characters of the password's SHA-1 hash are sent, see [Security model](../explanation/security-model.md#breached-passwords-are-refused-without-sending-them).

| Setting | Default | Limits | Description |
|---|---|---|---|
| `Authora:Passwords:BreachCheck:Enabled` | `false` | | Whether new passwords are checked. Needs outgoing HTTPS to `api.pwnedpasswords.com`, which must have a public address. `appsettings.Development.json` sets it to `true`. |

If the check is on, Authora requests one range at startup. If that fails, it logs an error (event 9007) with the reason and starts all the same: until the service answers, passwords are accepted without the check.

## Password reset

Users who forgot their password ask for a reset link on the sign-in page, and administrators can send one from the admin API. Both need email delivery (`Authora:Email:Host`). The link points to `{Issuer}/account/reset-password` and works once.

| Setting | Default | Limits | Description |
|---|---|---|---|
| `Authora:PasswordReset:SelfServiceEnabled` | `true` | | Whether the sign-in page offers "Forgot password?". With `false`, `/account/forgot-password` returns `404`; links sent by an administrator still work. |

## Email verification

Users confirm their Email with a link to `{Issuer}/account/verify-email`, which sets `email_verified` to `true` (see [Email verification](oauth-endpoints.md#email-verification)). Sending links needs email delivery (`Authora:Email:Host`); without it, administrators can only mark addresses as verified.

| Setting | Default | Limits | Description |
|---|---|---|---|
| `Authora:EmailVerification:SendAutomatically` | `true` | | Whether a link is sent in the background when a User is created with a password or their Email changes to a different address. With `false`, administrators send links with `POST /api/users/{id}/email-verification`. |

## Bootstrap

Used when Authora starts. Nothing is created a second time.

| Setting | Default | Description |
|---|---|---|
| `Authora:Bootstrap:Administrator:Email` | not set | Email of the first administrator. If no administrator who can sign in exists and this is set, Authora creates one. |
| `Authora:Bootstrap:Administrator:Password` | not set | Initial password, 12 to 128 characters and not a common one. Required while the administrator still has to be created. Remove it afterwards; Authora logs event 7007 while it is set. |

## Admin interface

| Setting | Default | Description |
|---|---|---|
| `Authora:AdminUi:Enabled` | `true` | When `false`, `/admin/*` answers `404` and its Client is not created. An existing Client is kept. |

## Cleanup

A background service deletes expired data.

| Setting | Default | Limits | Description |
|---|---|---|---|
| `Authora:Cleanup:Retention` | `7.00:00:00` | at least 1 day | How long Authorization Codes, Grants, tokens, Sessions and the one-time tokens of email links are kept after they expired or were revoked. Pending sign-ins, passkey challenges, pushed authorization requests and the records of used DPoP proofs are deleted as soon as they expired (or, for pushed requests, were used). Reuse of a consumed code or Refresh Token is only detected while its row exists. Grants approved in a Session that is not revoked are kept until it is, so its Clients can still be notified (back-channel logout). |
| `Authora:Cleanup:AuditRetention` | `365.00:00:00` | at least 30 days | How long audit events are kept. |

## Metrics and traces

| Setting | Default | Limits | Description |
|---|---|---|---|
| `Authora:Telemetry:Enabled` | `false` | | Turns on the OpenTelemetry SDK and exports metrics and traces with OTLP. Off, nothing is sent anywhere. |

Where and how the data is sent is configured with the standard environment variables of OpenTelemetry, which the SDK reads itself; Authora has no copies of them:

| Variable | Default | Use |
|---|---|---|
| `OTEL_EXPORTER_OTLP_ENDPOINT` | `http://localhost:4317` | The OTLP receiver, usually an OpenTelemetry Collector. |
| `OTEL_EXPORTER_OTLP_PROTOCOL` | `grpc` | `grpc` or `http/protobuf`. With `http/protobuf`, the paths `/v1/metrics` and `/v1/traces` are added to the endpoint. |
| `OTEL_EXPORTER_OTLP_HEADERS` | | Headers of the export requests, e.g. `Authorization=Bearer …` for a hosted backend. |
| `OTEL_SERVICE_NAME` | `authora` | The service name. |
| `OTEL_RESOURCE_ATTRIBUTES` | | Further resource attributes, e.g. `deployment.environment.name=production`. `service.instance.id` is a new random Id per process unless set here. |

The per-signal variants (`OTEL_EXPORTER_OTLP_TRACES_ENDPOINT` etc.) and the batch and interval variables (`OTEL_METRIC_EXPORT_INTERVAL`, `OTEL_BSP_*`) work too. See [Monitor Authora](../how-to/monitor-authora.md) and [Metrics and traces](telemetry.md).

## Fixed values

These values cannot be changed. They are listed here because applications, firewalls and monitoring may depend on them.

| Area | Value |
|---|---|
| Authorization Codes | Work for 1 minute. |
| Pushed authorization requests | The `request_uri` must be used within 1 minute; from then on the User has 30 minutes to sign in and consent. |
| ID Tokens | Valid for 5 minutes. |
| CORS | The allowed origins (from the Redirect URIs of enabled Clients) are cached for 1 minute. |
| DPoP | The `iat` of a proof may lie at most 1 minute before or after the server's time. An accepted proof is remembered that long in `auth.dpop_proofs` to reject its reuse. |
| Signing keys | RSA with 3072 bits. A key is published 2 days before it signs, signs for 90 days and stays published for 2 more days. Every instance maintains and reads the keys every minute. See [Rotate signing keys](../how-to/rotate-signing-keys.md). |
| Back-channel logout | Each instance looks for due notifications every 5 seconds and sends up to 20 at the same time. A Client has 5 seconds to answer. Up to 10 attempts within 1 day after the Session ended: the first retry after 10 seconds, then twice as long each time, at most 1 hour. |
| External identity providers | A request to a provider may take 10 seconds, including reading the whole response. Requests use the default proxy settings of the host and never follow redirects. |
| Sign-in | 5 minutes after the password to complete the second factor. Sensitive changes to the own account need a sign-in within the last 10 minutes. A code by email works for 10 minutes and can be tried 5 times; a User gets at most 5 per hour, counted separately for browsers in which they signed in before and for all others. |
| Invitations | The link works for 7 days. |
| Password reset | The link works for 30 minutes. The sign-in page sends at most 3 per address and hour; further requests get the same answer but send nothing. Links sent by an administrator are not limited but count towards it. |
| Registration | The link works for 24 hours. An address gets at most 3 registration emails per hour. |
| Email verification | The link works for 24 hours. A signed-in User can request at most 3 per hour, also by changing their Email; links sent automatically or by an administrator count too, but are never held back. |
| Rate limits per minute and IP address | 5 submissions of `/account/forgot-password`, `/account/reset-password`, `/account/invitation` and `/account/verify-email` together, 5 requests for a verification link at `/account/email-verification`, 5 submissions of `/account/register` and `/account/register/confirm` together, 10 exports of the audit log. Downloads of the own data at `/account/data`: 3 per minute **and User**. Counted like the [limits that can be set](#rate-limits). Opening the pages is not limited. |
| Email | Connecting, signing in and sending may take 30 seconds per email. |
| Breached passwords | Authora requests `https://api.pwnedpasswords.com/range/{first 5 characters}` with `Add-Padding: true`. A password that appears in any breach is refused. After 3 seconds without an answer, it is accepted without the check (log event 9006). |
| First administrator | Named *Authora Administrator*; change the name in the admin interface. |
| Cleanup | Runs every hour, the first time one hour after startup. |
| Audit log | New events are sealed into the hash chain every 5 seconds. |
| Trace context | `traceparent` headers of incoming requests are ignored, so outside callers cannot choose trace Ids or force sampling. Every trace is recorded. |

## ASP.NET Core settings

Standard ASP.NET Core settings work as usual, for example:

| Setting | Use |
|---|---|
| `ASPNETCORE_ENVIRONMENT` | `Production` (default), `Development`. Only `Development` serves Swagger UI and relaxes the production checks. |
| `ASPNETCORE_URLS`, `ASPNETCORE_HTTP_PORTS` | Where Kestrel listens. The container image listens on HTTP port 8080. |
| `Kestrel:Certificates:Default:Path`, `…:KeyPath`, `…:Password` | TLS certificate when Kestrel terminates TLS. |
| `Logging:LogLevel:*` | Log levels. |
