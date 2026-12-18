# Run several instances

This guide shows how to run Authora as several identical instances behind a load balancer, against one PostgreSQL database, for availability and for upgrades without downtime. No instance is special and no sticky sessions are needed: any request can go to any instance.

A runnable example with two instances behind Caddy is in [`examples/several-instances`](../../examples/several-instances/compose.yaml).

## 1. Share what the instances must agree on

Every instance needs:

- **The same database.** All state lives in PostgreSQL: Sessions, codes, tokens, Grants, Consents and the audit log. Give every instance the same connection string.
- **The same Data Protection keys.** They protect the antiforgery tokens of the sign-in and consent forms, the cookies of the admin interface and of a sign-in through an external identity provider, the signing keys in the database, the secrets of authenticator apps and the Client Secrets of identity providers. Put `Authora:DataProtection:KeysPath` on a volume that every instance mounts, and give every instance the same certificate, see [Persist Data Protection keys](persist-data-protection-keys.md). Without a shared directory, a form loaded from one instance fails when it is sent to another, and administrators are signed out whenever the load balancer picks another instance. Outside `Development`, an instance without `KeysPath` does not start.
- **The same settings**, above all `Authora:OAuth:Issuer` and `AllowedHosts`. The Issuer is the public URL of the load balancer, not of an instance.

## 2. Put a load balancer in front

Configure the load balancer or reverse proxy like a single reverse proxy, see [Configure a reverse proxy](configure-a-reverse-proxy.md): it terminates TLS, forwards the original `Host` and sets `X-Forwarded-For` and `X-Forwarded-Proto`, and every instance trusts it through `Authora:ForwardedHeaders:KnownProxies` or `KnownNetworks`.

- **No sticky sessions.** Any request may go to any instance; the sign-in, the consent screen, the token endpoint, refresh and sign-out work when consecutive requests reach different instances.
- **Readiness: `GET /health`.** Route traffic only to instances that answer `200`. An instance answers `503` while its database is unreachable or migrations are pending, and as soon as it begins to shut down, see [Health checks](../reference/health-checks.md). Send the check with the public host name in the `Host` header (e.g. `health_headers { Host auth.example.com }` in Caddy): host filtering answers a request for the instance's own name, such as `authora-1:8080`, with `400`, and the load balancer then considers every instance down.
- **Liveness: `GET /health/live`.** Restart an instance only when this fails; it never touches the database, so a database outage does not restart every instance at once.

## 3. Set the rate limits at the proxy

Authora's rate limits (`Authora:RateLimiting:*`) count per instance, in memory. Behind a load balancer that spreads requests evenly, a client gets up to *number of instances × configured limit* requests per minute. Either lower the settings accordingly, or, better, limit at the proxy, where one counter sees all requests:

- the sign-in, second-factor and password pages (`POST /account/*`), the forgot-password, registration and email-verification pages,
- the token, revocation and introspection endpoints (`/oauth/token`, `/oauth/revoke`, `/oauth/introspect`).

Keep Authora's own limits as well, as a second line per instance. The per-account limits that are stored in the database, such as the lockout after failed sign-ins and the emails per address and hour, hold across all instances.

## 4. Let instances shut down cleanly

When an instance receives `SIGTERM` (`docker stop`, a Kubernetes rollout), it:

1. reports `Unhealthy` at `/health`, so the load balancer stops routing to it,
2. stops accepting connections and completes the requests in progress,
3. finishes the email it is sending and handles the queued password reset and registration requests,

all within the host's shutdown timeout, 30 seconds by default (`DOTNET_SHUTDOWNTIMEOUTSECONDS`). Emails that wait for delivery are stored in the database, so another instance sends them, or the next one that starts; after a crash or `SIGKILL`, the emails the instance had claimed follow after two minutes, and an email that was just being sent can arrive twice. Requests for a password reset or a registration are kept only in memory, because they can name addresses without an account, which Authora does not record: those still queued after the timeout, or at a crash, are lost (logged as 14026 and 14033), and Users ask again.

Give the orchestrator more time than the shutdown timeout before it kills the instance: `stop_grace_period: 40s` in Docker Compose (the default is 10 seconds), `terminationGracePeriodSeconds` above 30 in Kubernetes.

The instance stops listening right after `SIGTERM`, so a load balancer that only polls `/health` may still send it a few requests that fail. To avoid that, delay `SIGTERM` until the load balancer has noticed, e.g. with a Kubernetes `preStop` hook that sleeps for a few seconds, or remove the instance from the load balancer before you stop it.

## 5. Upgrade one instance at a time

1. Read the [changelog](../../CHANGELOG.md) of the new version. Its *Upgrading* section says whether the migrations can be applied while the previous version runs.
2. Apply the migrations with the [command `migrate`](upgrade-authora.md#option-2-the-command-migrate). It takes a lock, so several deployment jobs may run it at once. Leave `Authora:Database:MigrateAtStartup` off, or the first new instance changes the schema while the old ones still run.
3. Replace the instances one at a time, waiting until each new one reports `Healthy` at `/health` before stopping the next old one.

If the changelog does not say that the migrations are compatible with the running version, stop all instances before step 2 and start the new ones after it. While old and new instances run side by side, both versions serve requests against the same database, so do not skip this check.

## What runs once and what runs on every instance

Every instance runs the same background services. Work that must happen once takes a PostgreSQL advisory lock or claims rows with `FOR UPDATE SKIP LOCKED`, so no instance is a leader and any of them can fail:

| Work | Runs | How it is coordinated |
|---|---|---|
| Migrations, if `Authora:Database:MigrateAtStartup` is on | Every instance, at startup | Advisory lock: one instance applies them, the others wait. |
| Seeding at startup | Every instance | Advisory lock: instances that start at the same time seed one after another; the later ones find everything in place. |
| Sealing the audit log into the hash chain | Every instance, every 5 seconds | Advisory lock: one chain without gaps or forks. |
| Cleanup of expired data | Every instance, every hour | Advisory lock for the whole run: an instance that finds a run in progress skips its own (log event 8009). |
| Maintaining the signing keys (first key, next key, promotion, removal) | Every instance, at startup and every minute | Advisory lock: one instance changes the key set at a time; an instance that finds it held skips its run (log event 25015). Every instance then reads the keys again. |
| Sending queued emails | Every instance, when it queued one and every 5 seconds | Claimed rows (`FOR UPDATE SKIP LOCKED`): one instance sends an email. |
| Handling password reset and registration requests | The instance that queued them | In memory, see [step 4](#_4-let-instances-shut-down-cleanly). |

Some data is cached per instance and changes through the admin API reach the other instances with a delay:

- the Branding, after at most 30 seconds,
- the allowed CORS origins of Clients, after at most 1 minute,
- the discovery documents and keys of external identity providers, which are fetched from the provider and cached; the settings of a provider itself (Client Id, Secret, enabled) are read from the database on every sign-in.

Everything else, e.g. Clients, Users, admin roles, Sessions and revocations, takes effect on every instance at once.
