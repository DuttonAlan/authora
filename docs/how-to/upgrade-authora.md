# Apply database migrations and upgrade

Every new version of Authora may bring migrations, which change the database schema. By default, Authora does not apply them itself, so a new version never changes your database before you backed it up. This guide shows the order of an upgrade and three ways to apply the migrations:

| Way | Use it when |
|---|---|
| [At startup](#option-1-at-startup) | You run a single instance and want the simplest upgrade. |
| [The command `migrate`](#option-2-the-command-migrate) | You run several instances, or the server's database user may not change the schema. |
| [An SQL script](#option-3-an-sql-script) | You want to review the SQL, or a database administrator runs it. |

## Upgrade steps

1. Read the [changelog](../../CHANGELOG.md) for the new version, especially the sections *Changed*, *Removed* and *Security*.
2. [Back up the database](back-up-and-restore.md).
3. Apply the migrations of the new version (below). With option 1, skip this step.
4. Deploy the new server version.
5. Check `GET /health`. It reports `Unhealthy` (`503`) while migrations are pending, and Authora logs event 7011 at startup.

Authora does not promise that a running server version keeps working with the schema of a newer version. Stop all instances before step 3 (with option 1, before step 4), unless the changelog says that a release can be applied while the previous version runs. Then you can replace the instances one at a time, see [Run several instances](run-several-instances.md#_5-upgrade-one-instance-at-a-time).

To go back to the old version, [restore the backup](back-up-and-restore.md#restore) from step 2 and start the old server version. Migrations cannot be undone.

Every change to Authora is tested with an upgrade from the previous release, if that release can be upgraded (`tests/upgrade/run.sh`): Users stay signed in, and passwords, authenticator apps, Client Secrets, Refresh Tokens and rights keep working. If you skip releases, read the changelog of each one.

## From version 0.7.0 or earlier

Databases of version 0.7.0 and earlier cannot be upgraded, because later versions start with a new first migration. On such a database, the migrations stop with an error and change nothing. Create the database again:

1. **Save what you need** while the old version runs, with the [admin API](../reference/admin-api.md): Users, Groups, Scopes, Clients and, if you must keep it, the [audit log](verify-the-audit-log.md#archive-an-export).
2. Stop all instances and [back up the database](back-up-and-restore.md).
3. Delete the database and create it again. This deletes all Users, applications, signing keys and the audit log:

   ```sh
   psql --dbname=postgres --command='DROP DATABASE authora WITH (FORCE)'
   psql --dbname=postgres --command='CREATE DATABASE authora OWNER authora_migrator'
   ```

   If you use the Docker Compose file of this repository, `docker compose down --volumes` does the same. It also deletes the Data Protection keys.
4. Apply the migrations (below), and give the server's database user its rights again, see [Prepare the database](deploy-to-production.md#_2-prepare-the-database).
5. Start the new version with the settings for the [first administrator](../reference/configuration.md#bootstrap), and set up your Users and applications again.

Everything gets a new Id. Applications need their new Client Id and Client Secret, and Users a new password. The `sub` of every User changes too, so applications that store it must assign their accounts again.

## Option 1: at startup

Set this for the server:

```sh
Authora__Database__MigrateAtStartup=true
```

Authora then applies pending migrations whenever it starts, before it serves requests. An upgrade is a backup, a new image and a restart.

The database user of the server must own the schema, so it can also change the audit log. If you want to rule that out, use option 2 with [two database users](deploy-to-production.md#_2-prepare-the-database).

## Option 2: the command `migrate`

Run the image of the new version with the command `migrate` and the connection string of the user that owns the schema:

```sh
docker run --rm \
  -e ConnectionStrings__Database="Host=…;Database=authora;Username=authora_migrator;Password=…" \
  ghcr.io/duttonalan/authora:0.7.0 migrate
```

It needs no other settings. It applies all pending migrations under a lock, so it is safe to run from several deployment jobs at once, ends with `Done.` and exits. If it fails, the exit code is not 0. From source, the command is `dotnet run --project src/Authora.Api -- migrate`.

## Option 3: an SQL script

Create the script from the sources of the version you deploy:

```sh
dotnet tool install --global dotnet-ef
ConnectionStrings__Database="Host=localhost;Database=script" \
  dotnet ef migrations script --idempotent --project src/Authora.Infrastructure --startup-project src/Authora.Api -o migrate.sql
```

The connection string is a placeholder; creating the script never connects. The script is idempotent: it only applies migrations that are missing.

## After the migrations

If you use a separate, restricted database user for the server (see [Deploy to production](deploy-to-production.md#_2-prepare-the-database)), new tables get its permissions through the default privileges. Check the changelog for migrations that need a manual grant.
