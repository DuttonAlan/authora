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
- `[Authorize(AuthorizationPolicies.AdminApi)]` on the controller (the token needs the `authora.admin` scope), plus `[Authorize(PermissionNames.<Area>.<Action>)]` on each action.
- New Permission: add the constant and its entry in `All` in `src/Authora.Core/Application/Authorization/PermissionNames.cs`. The policy and the seeding (`IdentitySeeder`, at startup) follow automatically.
- Document every response code with `<response>` and `[ProducesResponseType]`; the XML comments feed Swagger.

Page texts: the English text is the key of `IStringLocalizer<PageTexts>`. Add the German text to `Localization/PageTexts.de.resx`; a missing translation silently shows English.
