---
name: add-use-case
description: Checklist for adding or extending an Authora use case or admin API endpoint, from the Core service to tests and docs. Use when a feature needs a new service, endpoint or Permission.
argument-hint: "[what the use case does]"
---

# Add a use case

Work through the steps that apply; skip the rest. Copy the style of the closest existing use case in the same area instead of surveying several. A small complete example: `src/Authora.Core/Application/Clients/Enable/EnableClientService.cs` and the `Enable` action in `ClientsController.cs`.

1. **Domain:** add the behaviour as a method on the entity, or a static `Create(...)`. Validate there with `DomainValidationException`.
2. **Repository:** extend the `I*Repository` in `Core/Abstractions` and its implementation in `Infrastructure/Persistence/Repositories`, only if no existing method fits.
3. **Model change:** follow the `add-migration` skill.
4. **Service:** `Core/Application/<Area>/<UseCase>/<Name>Service.cs` with one `ExecuteAsync`. Order: load or throw `NotFoundException`, return early for no-ops, change the entity, `auditLog.Record(...)`, save, log.
5. **Audit event:** add the type to `AuditEventTypes`. For a new area, also add it to `areas` in `src/Authora.AdminUi/wwwroot/js/views/audit.js`.
6. **Log event:** add it to the area's `*Log.cs` with the next free EventId.
7. **Registration:** `Core/ServiceCollectionExtensions.cs`, next to the services of the area.
8. **Permission:** reuse an existing one if it fits. Otherwise add the constant and its entry in `All` in `PermissionNames.cs`. Check that callers cannot grant more than they hold (`PrivilegeEscalationTests`).
9. **Endpoint:** thin controller action with `[Authorize(PermissionNames.…)]`, XML comments, and `<response>` plus `[ProducesResponseType]` for every status code.
10. **Admin interface:** if administrators need it there, extend the view in `js/views/` and hide it without the Permission (`context.can(...)`).
11. **Tests:** success, missing Permission (403), not found or invalid input, no-op, and the audit event. Extend the area's existing test class if there is one.
12. **Verify:** `dotnet build Authora.slnx`, then the affected test classes.
13. **Docs:** follow the `sync-docs` skill.

Finish with a short summary: what was added, which tests ran with which result, and anything skipped or left open. Do not commit.
