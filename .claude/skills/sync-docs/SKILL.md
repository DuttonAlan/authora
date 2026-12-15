---
name: sync-docs
description: Update Authora's docs and changelog to match the code changes in the working tree, reading only the affected sections. Use when a change touches endpoints, settings, events, pages or flows.
---

# Sync the docs with the change

The reference pages are up to 65 KB. Never read one completely.

1. List what changed. Skip this if you made the changes in this conversation.
   ```sh
   git status --short
   git diff HEAD --stat -- . ':!*.Designer.cs' ':!*ModelSnapshot.cs'
   ```
   Then diff only the files that matter. Untracked files are not in the diff; read them directly.
2. Map the changes to pages:

   | Change | Page |
   |---|---|
   | Admin endpoint or Permission | `docs/reference/admin-api.md` |
   | `/oauth/*` endpoint, sign-in or account page | `docs/reference/oauth-endpoints.md` |
   | Claims, ID Token, discovery, logout | `docs/reference/openid-connect.md` |
   | Setting, default or limit | `docs/reference/configuration.md` |
   | `AuditEventTypes` | `docs/reference/audit-events.md` |
   | `*Log.cs` | `docs/reference/log-events.md` (also the table *Ranges*) |
   | Metric or span | `docs/reference/telemetry.md` |
   | Header, CSP, cookie | `docs/reference/http-security.md` |
   | Health check | `docs/reference/health-checks.md` |
   | Supported spec or limitation | `docs/reference/standards.md` |
   | Security rule or reasoning | `docs/explanation/` |
   | A task works differently | `docs/how-to/`, `docs/tutorials/` |

3. Find the section by searching headings (`^#{2,3} `) and the endpoint, setting or event name in `docs/**/*.md`. Read only those ranges. The same search finds guides that mention the old behaviour.
4. Edit in the style of the surrounding text: short, exact, same table format and the same capitalized terms (User, Client, Permission).
5. Add an entry to `CHANGELOG.md` under *Unreleased* for a user-visible change, one or two sentences from the user's point of view. Breaking changes and steps for operators go under *Upgrading*. Read only the top of the file.
6. For a new page, add it to the sidebar in `docs/.vitepress/config.mts`. After adding pages or links, run `npm run build` in `docs/` (`npm ci` first if `node_modules` is missing).

Finish with the list of updated pages. Name anything you left unchanged on purpose.
