---
name: release-check
description: Check that the working tree is ready to be released.
argument-hint: "[version, e.g. 0.8.0]"
disable-model-invocation: true
---

# Release check

Target version: $ARGUMENTS

Check and report; do not change files, commit or tag unless the user asks. Keep command output short: write long logs to a file in the scratchpad and read only the end or the failures.

1. **Version:** search for the previous version number in `src/*/*.csproj`, `.github/ISSUE_TEMPLATE/bug_report.yml` and `docs/` (image tags in how-to guides, `service.version` in `telemetry.md`). List places that still have the old one. Older mentions in `CHANGELOG.md` are history.
2. **Changelog:** compare the entries of the release with `git log <previous tag>..HEAD --oneline`. Report missing user-visible changes, and breaking changes or new migrations that *Upgrading* does not mention.
3. **Build and tests:**
   ```sh
   dotnet build Authora.slnx -c Release
   dotnet test --solution Authora.slnx
   dotnet ef migrations has-pending-model-changes --project src/Authora.Infrastructure --startup-project src/Authora.Api
   ```
4. **Docs:** `npm ci && npm run build` in `docs/`.
5. **Container tests:** slow, need bash and Docker. CI runs them for the release tag too, so ask the user whether to run them locally. Run them in the background, one after the other:
   ```sh
   bash tests/upgrade/run.sh       # upgrade from the previous release, and restored backups
   bash tests/conformance/run.sh   # OpenID conformance suite; KEEP_RUNNING=1 keeps its UI at https://localhost.emobix.co.uk:8443
   ```

6. **Image scan:** the last runs of the workflow on `main` and of the weekly scan (`gh run list --workflow image-scan.yml --limit 5`) succeeded; a failed scan blocks the release. List the entries of `.trivyignore` whose `exp:` date has passed or that are no longer needed.

Report a table with each check and its result, then what must be fixed before the release. The user commits, tags and pushes.
