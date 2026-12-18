# Getting started

In this tutorial you run Authora on your own computer with Docker Compose, sign in to the admin interface as the first administrator, and look around. It takes a few minutes.

When you are done, you will have Authora running at `https://localhost:8443`, with a PostgreSQL database and an administrator account. The [next tutorial](first-application.md) builds on it.

> This setup is for trying Authora out. It uses a self-signed certificate and keeps its keys in a local folder. To run Authora for real users, follow [Deploy to production](../how-to/deploy-to-production.md).

## What you need

- [Docker](https://docs.docker.com/get-docker/) with Docker Compose v2 (`docker compose version` prints a version)

## 1. Get the Compose file

Download [`compose.yaml`](../../examples/quick-start/compose.yaml) into a new folder. It runs the published image of the latest release, so you do not need the source code:

```sh
mkdir authora
cd authora
curl -O https://getauthora.dev/compose.yaml
```

In Windows PowerShell, write `curl.exe` instead of `curl`.

## 2. Choose the passwords

In the same folder, create a file named `.env` with two passwords of your own:

```ini
POSTGRES_PASSWORD=a-long-random-database-password
AUTHORA_ADMIN_EMAIL=admin@example.com
AUTHORA_ADMIN_PASSWORD=choose-a-password-of-12-or-more-characters
```

`AUTHORA_ADMIN_EMAIL` and `AUTHORA_ADMIN_PASSWORD` are the credentials of the first administrator, whom Authora creates on its first start. The password must be 12 to 128 characters long.

## 3. Start Authora

```sh
docker compose up
```

The first start takes a moment, because Docker downloads the images. You see four services start:

1. `certificates`, which creates two self-signed certificates in the folder `secrets` and then exits. Authora needs them because it works only over HTTPS and sends email only over an encrypted connection.
2. `db`, the PostgreSQL database.
3. `mailpit`, the mail catcher. Every email Authora sends ends up there instead of in a real mailbox; you read them at <http://localhost:8025>.
4. `authora`, the server. On its first start, it creates the database tables.

The private keys in `secrets` are readable by every user of your computer. That is fine for trying Authora out, but not in production. The certificates are valid for one year; to renew them, delete the folder and start Authora again.

Authora is ready when the log shows:

```
authora-1  | Now listening on: https://[::]:8443
```

On the first start, the log also shows two `fail` messages about `__EFMigrationsHistory`. They are expected: Authora looks for that table before it creates it.

Leave this terminal open. In a second terminal, check that Authora answers:

```sh
curl -k https://localhost:8443/health
```

```json
{"status":"Healthy"}
```

The `-k` tells curl to accept the self-signed certificate.

## 4. Sign in to the admin interface

Open <https://localhost:8443/admin/> in your browser.

Your browser warns that the connection is not private, because it does not know your self-signed certificate. That is expected here: continue to the site (in Chrome: *Advanced* → *Proceed to localhost*; in Firefox: *Advanced* → *Accept the Risk and Continue*).

Authora shows its sign-in page. Sign in with the Email and password from your `.env` file.

You are now in the admin interface. Outside of this local setup, Authora would first ask you to set up a second factor, because administrators need one; the Docker Compose file turns that off. Notice that you were not asked whether the admin interface may access your account: it is a *first-party* application of Authora itself, so Authora skips that question. You will see the question in the next tutorial, for an application of your own.

## 5. Look around

Click through the pages in the navigation:

- **Users** shows one User: you. Open it to see your account, your Sessions and your admin role, **Administrator**.
- **Advanced** → **Scopes** lists the Scopes Authora created on its first start: `openid`, `profile`, `email` and `groups` for OpenID Connect, and `authora.admin` for the admin API.
- **Applications** lists `Authora Admin UI`. It is the admin interface you are using right now: it signs in at Authora like any other application.
- **Audit log** shows what has happened so far, including your sign-in (`account.sign-in`) and the creation of the first administrator (`system.administrator-bootstrapped`).

## 6. Remove the bootstrap password

The administrator exists now, so Authora no longer needs the password in `.env`. As long as it is there, Authora logs a warning on every start (event 7007).

1. In the admin interface, open **Users**, then your User, and set a new password.
2. In `.env`, delete the value of `AUTHORA_ADMIN_PASSWORD`, so the line reads `AUTHORA_ADMIN_PASSWORD=`.
3. Restart Authora: press `Ctrl+C` in the first terminal, then run `docker compose up` again.

Sign in with your new password.

## What you have learned

- Authora runs as a server next to a PostgreSQL database. Here it creates and updates the tables when it starts. That is a setting, which is off by default; see [Apply database migrations and upgrade](../how-to/upgrade-authora.md).
- Authora needs HTTPS, and sends email only over an encrypted connection.
- The first administrator comes from the configuration, and only on the first start.
- The admin interface is itself an application that signs in at Authora.

## Next steps

- Sign in to a small app: run the [ASP.NET Core example](../../examples/aspnet-core/README.md).
- See how sign-in works step by step: continue with [Your first application](first-application.md).
- To stop Authora, press `Ctrl+C`. `docker compose down` removes the containers but keeps the data; `docker compose down -v` also deletes the database.
