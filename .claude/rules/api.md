---
paths:
  - "src/Authora.Api/**"
---

# Authora.Api

Controllers are thin and call Core services. Razor Pages serve the browser flows (`/account/*`, `/oauth/authorize` consent).

Two authentication schemes, deliberately separated:
- **Session cookie** (`SessionAuthenticationHandler`): only for the Razor Pages.
- **Access Token** (`AccessTokenAuthenticationHandler`): Authora's own opaque tokens, the only scheme the admin API accepts.

Admin controllers:
- `[Authorize(AuthorizationPolicies.AdminApi)]` on the controller, nothing on the actions. The policy needs the `authora.admin` scope, MFA and an admin role; `AdminRoleHandler` decides by the method: `GET` needs Viewer or Administrator, everything else Administrator. So a `GET` must never change anything.
- `AdminApiAccessTests` finds new endpoints itself and checks that a Viewer cannot call the changing ones.
- Document every response code with `<response>` and `[ProducesResponseType]`; the XML comments feed Swagger.

Page texts: the English text is the key of `IStringLocalizer<PageTexts>`. Add the German text to `Localization/PageTexts.de.resx`; a missing translation silently shows English.
