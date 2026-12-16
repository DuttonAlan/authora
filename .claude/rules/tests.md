---
paths:
  - "tests/**"
---

# Tests

- Integration tests only, xunit v3 on Microsoft.Testing.Platform. `--filter-class` and `--filter-method` select tests, `--list-tests` lists them.
- `AuthoraApiFactory` (`WebApplicationFactory<Program>`) starts a PostgreSQL container, migrates it and runs in the environment `Testing`. It has helpers that create users, administrators, sessions, access tokens and public clients directly in the database. Search it for a helper before you write one.
- `AuthorizationCodeFlow` drives the full browser flow. External services have fakes (`Fake*.cs`).
- Clients use HTTPS. Clients created with own options must set `AuthoraApiFactory.BaseAddress`, because the antiforgery cookie is only issued over HTTPS.
- Test-wide build settings are in `tests/Directory.Build.props`.
- `tests/conformance` compares results with `expected-*.json` and fails on any difference, so a change to OIDC behaviour may need an update there. `tests/upgrade` tests the upgrade from the previous release (none up to 0.7.0 can be upgraded) and restored backups. Both run in CI.
