# Architecture

Authora is a single ASP.NET Core application backed by one PostgreSQL database. This page explains how it is put together and why. It is useful background for operators and the starting point for contributors.

## The big picture

```mermaid
flowchart TD
    accTitle: Architecture of Authora
    accDescr: Browsers reach the Razor Pages. Client applications, resource servers and the backend for frontend of the admin interface reach the controllers. Pages and controllers call Core, Core calls Infrastructure, and Infrastructure uses PostgreSQL and the Data Protection keys.
    Browser -- "sign-in, consent" --> Pages["Razor Pages<br/>/account/*, /oauth/authorize"]
    App["Client application"] -- "/oauth/token, /oauth/revoke,<br/>/oauth/userinfo" --> Controllers
    API["Resource server"] -- "/oauth/introspect" --> Controllers
    Admin["Admin interface<br/>(static files)"] -- "/api/* with cookie" --> BFF["Backend for frontend"] --> Controllers
    Pages --> Core
    Controllers["Controllers"] --> Core["Core: domain and use cases"]
    Core --> Infra["Infrastructure: EF Core, keys, background services"]
    Infra --> DB[("PostgreSQL<br/>identity · auth · audit")]
    Infra --> Keys[/"Data Protection keys"/]
```

One process serves everything: the OAuth and OpenID Connect endpoints, the sign-in and consent pages, the admin API and the admin interface. Background services in the same process clean up expired data, seal audit events and rotate signing keys. Several instances can run side by side; they coordinate through the database.

## Four projects

The code is split into three projects with a strict dependency direction, plus the admin interface:

```
Authora.AdminUi  ←  Authora.Api  →  Authora.Core  ←  Authora.Infrastructure
```

**Authora.Core** knows nothing about HTTP or databases. It contains:

- the **domain**: entities such as `User`, `Client`, `Group` and `Grant`. They are created through factory methods and changed through methods (`client.Enable()`, `user.JoinGroup(…)`) that enforce their rules, so an invalid object cannot exist.
- the **use cases**: one service class per action (`RegisterClientService`, `IssueTokenService`, …), each with a single `ExecuteAsync` method and its own request and response types.
- **abstractions** for what it needs from the outside: repositories, password and secret hashing, signing keys, transactions.

**Authora.Infrastructure** implements those abstractions with Entity Framework Core and PostgreSQL, encrypts and loads the signing keys, and runs the background services.

**Authora.Api** is the thin outer layer: controllers and Razor Pages that translate HTTP into calls to Core services, plus authentication, rate limiting, security headers and the wiring in `Program.cs`.

**Authora.AdminUi** holds the [admin interface](admin-interface.md): HTML, CSS and JavaScript modules without a build step, packaged as static files that Authora.Api serves under `/admin/`. It has no code of its own; the backend that signs administrators in stays in Authora.Api.

This split keeps the security rules in one place. Whether a request comes through the token endpoint, the admin API or the admin interface's backend, the same Core service applies the same checks.

## The database

PostgreSQL holds all state, in three schemas:

| Schema | Content |
|---|---|
| `identity` | Users, Groups, API Roles, Scopes, Clients with their Redirect URIs and Secret hashes. |
| `auth` | Sessions, Authorization Codes, Grants, Access and Refresh Tokens, as hashes only; also Consents and signing keys. |
| `audit` | Audit events and their hash chain. |

The schemas separate data by how it is used and protected. `auth` changes constantly; its Sessions, codes, Grants and tokens can be wiped [after restoring a backup](../how-to/back-up-and-restore.md#restore) without losing configuration. `audit` is append-only for the application user, so tables whose rows change are not in it.

Rules that must hold across concurrent requests, such as "never remove the last administrator", run in a transaction with a PostgreSQL advisory lock, so two instances cannot both pass the check.

By default, Authora does not change its schema at startup. Migrations are a separate, explicit step, the command `migrate`, so a deployment never alters the database by accident and the application user needs no rights to change the schema. A small installation can trade that for simpler upgrades with [`Authora:Database:MigrateAtStartup`](../reference/configuration.md#database).

## What a copy of the database is worth

A stolen copy can neither call APIs nor forge ID Tokens:

- **Passwords, Client Secrets, codes and tokens** are stored only as hashes: passwords with PBKDF2, the others with SHA-256.
- **Signing keys, the secrets of authenticator apps and the Client Secrets of identity providers** are encrypted with the Data Protection keys.
- **The Data Protection keys** are not in the database. They live in a separate directory and must be [backed up separately](../how-to/back-up-and-restore.md).

## Two ways to authenticate a request

Authora has two authentication schemes and keeps them apart on purpose:

| Scheme | Accepted by | Carries |
|---|---|---|
| Session cookie | The sign-in and consent pages only | The User's sign-in at Authora |
| Access Token | The admin API, UserInfo | A User's approval for a Client, with Scopes |

A Session cookie alone never grants access to the admin API. Even the admin interface, which runs in the same origin, gets an Access Token like any other Client. See [The admin interface](admin-interface.md).

## Background services

| Service | Job |
|---|---|
| Cleanup | Deletes expired and revoked codes, tokens, Grants and Sessions after a retention period, and old audit events. |
| Audit chain sealer | Seals new audit events into the hash chain every few seconds. |
| Signing key maintenance | Creates, promotes, retires and removes signing keys on schedule, and reads them again on every instance. |
| Email delivery | Sends the emails stored in the database, e.g. codes to sign in and verification links, and tries failed ones again until they expire. Handles password reset and registration requests, which are queued in memory. |

## Instances and background work

Authora runs as one or several identical instances against one database. There is no leader: every instance runs every background service, and work that must happen once is coordinated in PostgreSQL rather than in the instances.

- **Advisory locks** make the work wait or skip: seeding at startup waits for the instance that seeds first; the sealing of the audit log runs under one lock, so the chain has no gaps or forks; a cleanup run holds a lock for its whole duration, and an instance that finds it held skips its run; the maintenance of the signing keys runs under a lock, so only one instance changes them at a time.
- **Claimed rows:** emails waiting for delivery are rows of `auth.email_outbox`. Each instance claims a few at a time with `FOR UPDATE SKIP LOCKED`, so each email is sent by one instance, and the emails of an instance that crashed are sent by another one after two minutes.
- **Per instance** are the in-memory rate limits, the queues of password reset and registration requests (an instance handles what it queued, and handles the rest before it stops), the loaded signing keys, and short-lived caches of the Branding and of the CORS origins.

Everything a request needs from an earlier request lives in the database (Sessions, codes, tokens, Consents) or in values protected with the shared Data Protection keys (antiforgery tokens, the cookies of the admin interface and of external sign-ins), so consecutive requests can go to different instances without sticky sessions. See [Run several instances](../how-to/run-several-instances.md).

## Observability

Authora reports what it does in three ways: the [audit log](audit-log-integrity.md) in its own database, for who did what; structured [logs](../reference/log-events.md) with stable Event Ids; and, when `Authora:Telemetry:Enabled` is set, metrics and traces through OpenTelemetry (OTLP), see [Monitor Authora](../how-to/monitor-authora.md).

The instrumentation lives in Authora.Core as plain `System.Diagnostics`: a Meter and an ActivitySource, both named `Authora`. Only Authora.Api references the OpenTelemetry SDK, which exports them; without it, they cost next to nothing. What is measured, and why it contains no personal data, is in [Metrics and traces](../reference/telemetry.md).

## Startup

At startup, Authora:

1. validates every setting and refuses to start with an insecure or invalid configuration;
2. seeds what it needs to work: the System Scopes, the admin interface's Client and, if configured, the first administrator;
3. creates the first signing key if there is none, and loads the signing keys.

Seeding is idempotent and never overwrites changes an administrator made.
