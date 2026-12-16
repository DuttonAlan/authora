---
paths:
  - "src/Authora.AdminUi/**"
  - "src/Authora.Api/AdminUi/**"
  - "src/Authora.Api/Controllers/AdminUiController.cs"
---

# Admin interface

Static files in `src/Authora.AdminUi/wwwroot`: plain JavaScript modules, no build step, no third-party scripts. The backend for frontend is `AdminUiController` and `src/Authora.Api/AdminUi/`.

- The CSP forbids inline scripts and styles: no `style="…"` attributes, no `innerHTML`. Build DOM with `h()` from `js/dom.js`.
- The JavaScript never sees a token. The server runs the Authorization Code flow with PKCE as the seeded first-party Public Client `Authora Admin UI` (Redirect URI `{Issuer}/admin/callback`; first-party Clients skip the consent screen) and keeps the tokens in an encrypted `HttpOnly` cookie.
- Calls to `/api/*` send that cookie and the header `X-Authora-Admin: 1`. `AdminUiTokenMiddleware` turns the cookie into the Bearer token, so the API checks it like any other Client's.
- `GET /api/me` returns the User's admin role. Views hide what changes something unless `context.canChange` is set (Administrator). The API still checks the role.
- The files are static web assets with the base path `admin`: a publish copies them to `wwwroot/admin` of the API; in Development and tests `UseStaticWebAssets()` in `Program.cs` serves them from the project.

Design: `docs/explanation/admin-interface.md`.
