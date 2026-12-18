# CLAUDE.md

Authora is a self-hosted IAM platform: an OAuth 2.1 authorization server and OpenID Connect provider with an admin REST API, built on .NET 10, ASP.NET Core and EF Core with PostgreSQL.

## Git

Never run `git commit`, `git pull` or `git push`. Leave all changes uncommitted in the working tree; the user handles git.

## Commands

```sh
dotnet build Authora.slnx             # also the lint step: analyzer and style warnings are errors
dotnet test --project tests/Authora.Api.IntegrationTests --filter-class "*IdTokenTests"     # needs Docker
dotnet test --project tests/Authora.Api.IntegrationTests --filter-method "*Details_AsViewer_ReturnsChecks"
dotnet test --solution Authora.slnx   # all tests
dotnet run --project src/Authora.Api --launch-profile https   # sign-in needs HTTPS; admin UI at https://localhost:7178/admin/
```

Containers:
- `docker-compose.yml` builds this source: `docker compose up --build`, with `.env` from `.env.example`.
- `examples/quick-start/compose.yaml` runs the published image. Users download it from `main` as https://getauthora.dev/compose.yaml, so it must work with the latest release: no unreleased settings. Keep the two files in step otherwise.
- Production: `docs/how-to/deploy-to-production.md`.

While working, run only the test classes that cover the change. Run all tests once at the end of a larger change.

## Layout

Dependencies: `Authora.Api` → `Authora.Core` ← `Authora.Infrastructure`.

- `src/Authora.Core`: domain entities, use cases, interfaces. No EF Core or ASP.NET Core.
- `src/Authora.Infrastructure`: EF Core, repositories, migrations, security, background services.
- `src/Authora.Api`: controllers, Razor Pages for the browser flows, `Program.cs`.
- `src/Authora.AdminUi`: static files of the admin interface, served by the API under `/admin/`.
- `tests/Authora.Api.IntegrationTests`: the only test project.
- `docs/`: documentation and website. `docs/explanation/architecture.md` explains the design.

Details per area are in `.claude/rules/` and load when you open a matching file. Before you create the first file in an area, read its rule.

## Always

- Every `.cs` file starts with the copyright header (`file_header_template` in `.editorconfig`); public members need XML doc comments.
- Never log or audit secrets, passwords, codes or tokens, only their Ids. Store them only as hashes (`ISecretHasher`).
- Use `TimeProvider` for the current time; timestamps are UTC.
- Every model change needs a migration, every state change an audit event, every bug fix and new rule a test.
- A change to endpoints, settings, events or flows updates the matching docs. Every user-visible change gets an entry in `CHANGELOG.md` under *Unreleased*.
- Track bugs, planned work and shortcuts as GitHub issues, not in files.

## Reading large files

Many files are large: `docs/reference/*.md` and `CHANGELOG.md` up to 65 KB, some controllers and tests 40 to 75 KB. Search for the heading, method or term first, then read only that range.
