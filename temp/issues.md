# Issues to fix: changes since v0.6.0

Merged from two reviews of `v0.6.0..96eb678`, both dated 2026-12-15:

- **DR**: [differential review](Authora_DIFFERENTIAL_REVIEW_2026-12-15.md)
- **SE**: [sharp edges review](sharp-edges-since-v0.6.0.md)

Duplicates are combined, and the cited code was read again for every issue. Nothing was re-run: "reproduced" means that a review did so.

## Overview

There are no critical or high-severity issues.

| # | Severity | Issue | Source | Reproduced |
|---|---|---|---|---|
| **Before the release** | | | | |
| 1 | Medium | A non-administrator can set their own User attributes | DR M1 | Yes |
| 2 | Medium | Registration emails carry text chosen by a stranger | DR M2, SE 5 | Yes |
| 3 | Medium | Attribute names that applications treat as authorization are accepted | SE 1 | Yes |
| 4 | Medium | Releasing a new attribute skips consent | SE 2 | No |
| 5 | Medium | `email-templates.update` can be handed on by non-administrators | DR L1, SE 4 | No |
| 6 | Decision | Account deletion is turned on by the upgrade | DR note, SE | No |
| **Can follow later** | | | | |
| 7 | Medium | Making an attribute admin-only keeps the values Users entered | SE 3 | Yes |
| 8 | Low | Data export ignores the second-factor check | DR note, SE 7 | No |
| 9 | Low | Certain Unicode input gives a 500 | DR L2 | Yes |
| 10 | Low | List attributes can be made expensive | DR L3, SE 6 | Yes (time) |
| 11 | Low | A wrong breach-check endpoint silently disables the check | SE 8 | No |

The reviews disagreed on two severities. This list uses the higher one: issue 2 was Medium in DR and Low in SE, issue 5 was Low in DR and Medium in SE.

Issues 3, 4 and 6 are in the first group mainly because they are harder to change once installations use the features.

## Before the release

### 1. A non-administrator can set their own User attributes

**Where:** [UpdateUserService.cs:110](../src/Authora.Core/Application/Users/Update/UpdateUserService.cs#L110), [PrivilegeGuard.cs:43](../src/Authora.Core/Application/Authorization/PrivilegeGuard.cs#L43)

`PUT /api/users/{id}` accepts `attributes` with `users.update`, and the only check allows acting on yourself. A helpdesk User can set their own `approval_limit`, and applications receive it as a claim. For API Roles, Authora already forbids giving yourself rights in an application.

- Existing custom Roles with `users.update` gain this on upgrade, and the changelog does not mention it.
- A holder of `user-attributes.manage` gets the same result by making an attribute user-editable first.

**To do**
- [ ] Deny non-administrators changing their own attributes, unless the attribute is `IsUserEditable`. Audit the denial, as `EnsureCanAssignApiRoleToUserAsync` does.
- [ ] Add `user-attributes.manage` to `AdministratorOnlyPermissions`.
- [ ] Docs: user-editable attributes must not be used for authorization. Add the new rules to `admin-api.md` and `security-model.md`.
- [ ] Changelog: mention the wider effect of `users.update` in the upgrade notes.
- [ ] Test: a caller with `users.update` changes their own attributes.

### 2. Registration emails carry text chosen by a stranger

**Where:** [EmailContent.cs:149](../src/Authora.Core/Application/Email/EmailContent.cs#L149), [EmailRenderer.cs:145](../src/Authora.Core/Application/Email/EmailRenderer.cs#L145), [User.cs:769](../src/Authora.Core/Domain/Entities/User.cs#L769), greeting in [EmailTexts.resx:22](../src/Authora.Core/Resources/EmailTexts.resx#L22)

With registration on, anyone can enter any address and a first name of up to 50 characters, which opens the email. Line breaks and URLs are allowed, so the operator's mail server can be used to send phishing links to strangers. The text is HTML-encoded, so this is not script injection. Rate limits reduce the volume only. Registration is off by default.

**To do**
- [ ] Leave the entered name out of this email: neutral greeting, no recipient name, and no `user.firstName` or `user.lastName` placeholders for this email type.
- [ ] Reject control characters in `ValidateName`.
- [ ] Test: URL and line break in the registration name.

SE also suggests refusing names with `://`. That alone is not enough, because mail clients also link `evil.example/w`.

### 3. Attribute names that applications treat as authorization are accepted

**Where:** `ReservedNames` in [UserAttribute.cs:75](../src/Authora.Core/Domain/Entities/UserAttribute.cs#L75)

`roles` is refused, but `role` is not. .NET's default claim mapping treats both the same, so a user-editable attribute `role` with the value `admin` passes `User.IsInRole("admin")`. Applications that follow the docs (`MapInboundClaims = false`) avoid the mapping.

Names cannot be changed after creation, so reserving them later would leave existing attributes behind.

**To do**
- [ ] Reserve `role`, `permissions`, `scp`, `scopes`, `nameid`, `unique_name`, `upn`, `oid` and `tid`. Consider `is_admin`.
- [ ] Warn in the admin interface when an attribute is both user-editable and released by a Scope, because no list covers every name.
- [ ] Test and docs for the new reserved names.

### 4. Releasing a new attribute skips consent

**Where:** [UpdateScopeService.cs:61](../src/Authora.Core/Application/Scopes/Update/UpdateScopeService.cs#L61), [Authorize.cshtml:32](../src/Authora.Api/Pages/OAuth/Authorize.cshtml#L32)

Consent is stored per Scope. If an administrator adds `salary` to `profile`, every Client with an existing Consent for `profile` receives it without asking again. The consent screen does not list attributes either. `docs/explanation/access-model.md` says that applications learn attributes "only with the User's approval of that Scope", which is misleading here.

**To do**
- [ ] Decide on the design:
  - **Full:** list released attributes on the consent screen, and ask again when a Scope releases more than was approved.
  - **Minimum:** a confirmation in the admin interface when an attribute is added to a Scope, plus corrected docs.
- [ ] Implement it, with tests.

### 5. `email-templates.update` can be handed on by non-administrators

**Where:** [PrivilegeGuard.cs:43](../src/Authora.Core/Application/Authorization/PrivilegeGuard.cs#L43)

Its holder controls the text of every security email, including those to administrators, and can add a phishing URL. Comparable Permissions (`webhooks.manage`, `sign-in-policy.update`, `registration.update`) can only be given out by an administrator. The built-in button and link cannot be redirected, and changes are audited.

**To do**
- [ ] Add it to `AdministratorOnlyPermissions`.
- [ ] Add it to the rules in `admin-api.md` and `security-model.md`.
- [ ] Test: a non-administrator tries to grant it.

### 6. Decision: account deletion is turned on by the upgrade

**Where:** [migration `AccountDeletionSetting`](../src/Authora.Infrastructure/Persistence/Migrations/20261213204403_AccountDeletionSetting.cs), [RegistrationPolicy.cs:46](../src/Authora.Core/Domain/Entities/RegistrationPolicy.cs#L46)

After the upgrade, Users of existing installations can delete their own account, which cannot be undone. The changelog says so clearly. DR accepts this; SE recommends off for upgraded installations and on for new ones.

**To do**
- [ ] Decide whether to keep the default.
- [ ] If it changes: the migration default covers only installations with a saved registration policy. Without one, the default in `RegistrationPolicy` applies, so upgraded installations need a saved row too.

## Can follow later

### 7. Making an attribute admin-only keeps the values Users entered

**Where:** `SetUserEditable` in [UserAttribute.cs:311](../src/Authora.Core/Domain/Entities/UserAttribute.cs#L311)

After `isUserEditable` is turned off, values that Users entered stay stored and are still released. `/account` then shows them as *Set by your administrator*, and applications may trust them.

**To do**
- [ ] When the switch is turned off, show how many Users have a value and offer to clear them.
- [ ] Document the behaviour. This part is small enough for the release.

### 8. Data export ignores the second-factor check

**Where:** [ExportAccountDataService.cs:96](../src/Authora.Core/Application/Account/ExportData/ExportAccountDataService.cs#L96)

The service never reads `NeedsStepUp` and does not ask for a recent sign-in, while account deletion requires both. A hijacked Session can download the profile, IP addresses, Sessions and audit history. The guard also logs that a step-up is needed, although none follows. The export contains no credentials, and the docs currently accept this risk.

**To do**
- [ ] Require the same recent sign-in and step-up as account deletion.
- [ ] Update the docs and add a test.

### 9. Certain Unicode input gives a 500

Nothing is saved in either case, so the effect is a confusing error.

- **Emoji at the cut:** audit details are cut at a fixed length. If the cut splits an emoji, PostgreSQL refuses the text and the save fails. Reproduced in [UpdateEmailTemplateService.cs:107](../src/Authora.Core/Application/EmailTemplates/Update/UpdateEmailTemplateService.cs#L107). The same cut is in [AuditEvent.cs:161](../src/Authora.Core/Domain/Entities/AuditEvent.cs#L161), [UserAttributeAuditDetails.cs:36](../src/Authora.Core/Application/UserAttributes/UserAttributeAuditDetails.cs#L36), [ConsentAuditDetails.cs:26](../src/Authora.Core/Application/Consents/ConsentAuditDetails.cs#L26) and [IssueTokenService.cs:242](../src/Authora.Core/Application/OAuth/Token/IssueTokenService.cs#L242).
- **Incomplete surrogate in an attribute value:** `"\ud800"` makes `GetString()` throw in `Normalize` ([UserAttribute.cs:338](../src/Authora.Core/Domain/Entities/UserAttribute.cs#L338), also lines 364 and 392).

**To do**
- [ ] One shared shortening helper that never splits a surrogate pair. Also check the cuts of `LastError` in `WebhookDelivery.cs` and `BackchannelLogoutNotification.cs`, which neither review listed.
- [ ] Throw `DomainValidationException` (400) for the attribute value.
- [ ] Tests for both cases.

### 10. List attributes can be made expensive

**Where:** `Normalize` and `CheckText` in [UserAttribute.cs:398](../src/Authora.Core/Domain/Entities/UserAttribute.cs#L398)

This needs a list attribute that Users may edit; the CPU part also needs a badly written pattern.

- **CPU:** the 100 ms limit applies per entry, and the limit of 100 entries is checked only after all were matched. SE measured 10.5 s for 500 entries.
- **Size:** a list can hold about 100 KB, which is loaded with the User and copied into every token that releases it.

**To do**
- [ ] Check the number of entries before matching.
- [ ] Use one time budget for the whole list, or `RegexOptions.NonBacktracking`, which does not support every pattern.
- [ ] Cap the total size of a list.

### 11. A wrong breach-check endpoint silently disables the check

**Where:** [PwnedPasswordsChecker.cs:66](../src/Authora.Infrastructure/Security/PwnedPasswordsChecker.cs#L66), [BreachCheckOptionsValidator.cs:38](../src/Authora.Core/Application/Users/SetPassword/BreachCheckOptionsValidator.cs#L38)

Accepting passwords during an outage is documented and fine. A permanently wrong URL behaves the same way, and only log event 9006 and a metric show it. `MinimumBreachCount` has no upper limit, so a very large value also disables the check in practice.

**To do**
- [ ] Request one range at startup and log an error if it fails, without stopping the start.
- [ ] Set an upper limit for `MinimumBreachCount`.

## Not covered by the reviews

- The OpenID conformance suite and the upgrade test were not run. Run both before the release.
- The admin interface, the German translations and the website were only skimmed or skipped.
