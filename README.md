# <img src="docs/public/logo.svg" alt="" width="40" height="40" align="top"> Authora

**Sign-in for your apps, on your own server.**

The free, self-hosted OAuth 2.1 and OpenID Connect server for your applications.<br>
One container, one PostgreSQL database, no per-user pricing.

[![Latest release](https://img.shields.io/github/v/release/DuttonAlan/Authora?sort=semver)](https://github.com/DuttonAlan/Authora/releases)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE.txt)
[![OpenID conformance](https://github.com/DuttonAlan/Authora/actions/workflows/conformance.yml/badge.svg)](docs/reference/standards.md#conformance-testing)

[**Website**](https://getauthora.dev/) ·
[**Get started**](docs/tutorials/getting-started.md) ·
[**Documentation**](docs/README.md) ·
[**Changelog**](CHANGELOG.md) ·
[**Report a bug**](https://github.com/DuttonAlan/Authora/issues/new/choose)

<p>
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/public/screenshots/admin-overview-dark.png">
    <img src="docs/public/screenshots/admin-overview-light.png" alt="The overview of Authora's admin interface: sign-ins, failed sign-ins, Client tokens issued and Users over the last 14 days, a chart of sign-ins per day and activity by area." width="900">
  </picture>
</p>

---

## Why Authora?

Every app needs sign-in, and nobody wants to build it twice. The big identity servers can do everything, and you pay for that in setup time, memory and moving parts. Hosted services are easy until the bill grows with your users, or your users' data has to stay on your own hardware.

Authora sits in between, and it is yours from end to end:

- **Your apps speak the standard.** Your applications send people to Authora to sign in and get back standard tokens, so any OpenID Connect library works with it: ASP.NET Core, `oidc-client-ts`, Spring, Django, you name it.
- **Your setup stays small.** One container and one database. Nothing else to run, and nothing to subscribe to.
- **Your users are yours.** Accounts, sessions and the audit log live in your own PostgreSQL database. No hosted service sits in between.

You get two-step verification, passkeys, sign-in with Google, an admin interface and an audit log without writing a line of auth code.

```mermaid
sequenceDiagram
    autonumber
    actor User
    participant App as Your app
    participant Authora
    User->>App: Open the app
    App->>Authora: Redirect to sign-in (Authorization Code + PKCE)
    User->>Authora: Password, then TOTP or passkey
    Authora->>App: Authorization Code
    App->>Authora: Exchange code for tokens
    Authora-->>App: ID Token, Access Token, Refresh Token
    App-->>User: You're in
```

## Features

**For developers**

- **OAuth 2.1 and OpenID Connect**: Authorization Code with PKCE required by default, Client Credentials, ID Tokens, UserInfo, discovery and JWKS
- **Rotating Refresh Tokens** with reuse detection: a stolen token is caught on its second use
- **Tokens for your APIs**: audience-restricted Access Tokens, opaque by default and revoked instantly, JWT per API if you want them, plus introspection and revocation
- **Sender-constrained tokens** with DPoP, and pushed authorization requests
- **Sign-out that reaches your apps**: RP-initiated and back-channel logout

**For administrators**

- **Admin interface** at `/admin` that never hands a token to the browser, and a REST API for everything in it
- **Users, Groups and API Roles**, with Groups and Roles as claims for your applications, and two admin roles: Viewer and Administrator
- **Two-step verification** with authenticator apps (TOTP), recovery codes and passkeys (WebAuthn): required for administrators by default, for everyone or per application if you like
- **External identity providers**: sign in with Google or any OpenID Connect provider, with safe account linking
- **Your sign-in pages**: your name, logo and colors on the sign-in, consent and account pages, in English and German

**For operators**

- **Secure by default**: only hashes of secrets and tokens stored, strict headers and cookies, and Authora refuses to start with an insecure production configuration
- **An audit log you can prove**: every event is sealed into a hash chain you can verify and stream to other systems
- **Automatic signing keys**: generated, published ahead, rotated and retired by Authora, without a restart
- **Observable**: health checks, metrics, traces and documented log events
- **Container images** for the server and its migrations on GitHub Container Registry

## Quick start

Two container images and a PostgreSQL database. Start it on your laptop with Docker Compose, then move the same images to production. You need Docker and OpenSSL.

```sh
git clone https://github.com/DuttonAlan/Authora.git && cd Authora

mkdir -p secrets
openssl req -x509 -newkey rsa:2048 -nodes -days 365 -subj "/CN=localhost" \
  -addext "subjectAltName=DNS:localhost,IP:127.0.0.1" -keyout secrets/tls.key -out secrets/tls.crt
openssl req -x509 -newkey rsa:2048 -nodes -days 365 -subj "/CN=mailpit" \
  -addext "subjectAltName=DNS:mailpit" -keyout secrets/mail-tls.key -out secrets/mail-tls.crt
chmod 644 secrets/*

cp .env.example .env    # then set POSTGRES_PASSWORD and AUTHORA_ADMIN_PASSWORD
docker compose up --build
```

On Windows, run the commands in Git Bash and enter `export MSYS_NO_PATHCONV=1` first. Otherwise Git Bash turns `/CN=localhost` into a file path, and `openssl` fails.

Open <https://localhost:8443/admin/>, accept the self-signed certificate, and sign in with the administrator from `.env`.

From there, the [ASP.NET Core example](examples/aspnet-core/README.md) is a small app you can sign in to, and [Your first application](docs/tutorials/first-application.md) shows each step of the protocol by hand. For production, use the published images `ghcr.io/duttonalan/authora` and `ghcr.io/duttonalan/authora-migrator` and follow [Deploy to production](docs/how-to/deploy-to-production.md).

## Connect an application

Register a Client in the admin interface, then point any OpenID Connect library at Authora. In ASP.NET Core:

```csharp
builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = OpenIdConnectDefaults.AuthenticationScheme;
    })
    .AddCookie()
    .AddOpenIdConnect(options =>
    {
        options.Authority = "https://auth.example.com";
        options.ClientId = builder.Configuration["Authora:ClientId"];
        options.ClientSecret = builder.Configuration["Authora:ClientSecret"];
        options.ResponseType = OpenIdConnectResponseType.Code;
        options.ResponseMode = OpenIdConnectResponseMode.Query;
    });
```

A runnable app is in [`examples/aspnet-core`](examples/aspnet-core/README.md). More examples, including a single-page app, are in [Connect an application](docs/how-to/connect-an-application.md) and [Protect an API](docs/how-to/protect-an-api.md).

## Standards

| Area | Supported |
| --- | --- |
| OAuth | OAuth 2.1, PKCE (RFC 7636), Revocation (RFC 7009), Introspection (RFC 7662), Server Metadata (RFC 8414), Resource Indicators (RFC 8707), JWT Access Tokens (RFC 9068), PAR (RFC 9126), `iss` in responses (RFC 9207), DPoP (RFC 9449), JWK (RFC 7517), Problem Details (RFC 9457) |
| OpenID Connect | Core 1.0, Discovery 1.0, RP-Initiated Logout 1.0, Back-Channel Logout 1.0, and Relying Party of external providers |
| Sign-in | TOTP (RFC 6238), WebAuthn Level 2 (passkeys), Authentication Method Reference Values (RFC 8176) |

Every pull request runs the OpenID Foundation's conformance suite against the container: 48 test modules in the **Basic OP** (35), **RP-Initiated Logout OP** (11) and **Back-Channel Logout OP** (2) plans, and none of them fails. A result that changes fails the build. Authora is not certified. Details and known limitations: [Standards and limitations](docs/reference/standards.md).

## Small on purpose

Authora covers sign-in for the applications you run, and leaves out what a small project rarely needs: no SMS codes, no front-channel logout, no SAML, no dynamic Client registration, no device flow. The [full list](docs/reference/standards.md#not-supported) is honest about what is missing.

> [!WARNING]
> **Authora is young.** Try it, build on it, and report what you find, but weigh that before you protect production data with it. Read the [security model](docs/explanation/security-model.md) first.

## Documentation

Everything lives in [`docs/`](docs/README.md) and on the website at **<https://getauthora.dev/>**:

| | |
| --- | --- |
| **Tutorials** | [Getting started](docs/tutorials/getting-started.md) · [Your first application](docs/tutorials/first-application.md) |
| **How-to guides** | [Deploy to production](docs/how-to/deploy-to-production.md) · [Connect an application](docs/how-to/connect-an-application.md) · [Protect an API](docs/how-to/protect-an-api.md) · [Customize the sign-in pages](docs/how-to/customize-the-sign-in-pages.md) · [Sign in with Google](docs/how-to/sign-in-with-google.md) · [Require MFA](docs/how-to/require-multi-factor-authentication.md) · [Rotate signing keys](docs/how-to/rotate-signing-keys.md) · [Monitor Authora](docs/how-to/monitor-authora.md) · [and more](docs/README.md) |
| **Reference** | [Configuration](docs/reference/configuration.md) · [OAuth endpoints](docs/reference/oauth-endpoints.md) · [OpenID Connect](docs/reference/openid-connect.md) · [Admin API](docs/reference/admin-api.md) · [Audit events](docs/reference/audit-events.md) |
| **Explanation** | [Architecture](docs/explanation/architecture.md) · [Access model](docs/explanation/access-model.md) · [Tokens and sessions](docs/explanation/tokens-and-sessions.md) · [Security model](docs/explanation/security-model.md) · [Audit log integrity](docs/explanation/audit-log-integrity.md) |

## Contributing

Authora is built in the open and contributions of every size are welcome: a bug report, a typo fix in the docs, a test against your favorite OIDC library, or a new feature.

- Ideas and questions: open an [issue](https://github.com/DuttonAlan/Authora/issues)
- Found a bug? Use the [bug report template](https://github.com/DuttonAlan/Authora/issues/new/choose)
- Want to write code? [CONTRIBUTING.md](CONTRIBUTING.md) shows how to build, test and submit a change
- Please follow the [Code of Conduct](CODE_OF_CONDUCT.md)

## Security

Please **do not** report vulnerabilities in public issues. [SECURITY.md](SECURITY.md) explains how to report them privately.

## License

Authora is [MIT licensed](LICENSE.txt) © Alan Dutton.

<div align="center">

If Authora saves you from writing another login page, consider giving it a ⭐

</div>
