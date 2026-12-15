---
name: add-migration
description: Create and check an EF Core migration for Authora. Use after changing an entity, its configuration or AuthoraContext.
argument-hint: "[MigrationName]"
---

# Add a migration

1. Change the entity and its configuration in `src/Authora.Infrastructure/Persistence/Configurations/` first. A new table goes into the schema that the persistence rule names; nothing that is updated goes into `audit`.
2. Create it with a short PascalCase name that says what changes, e.g. `SessionDevices`:
   ```sh
   dotnet ef migrations add <Name> --project src/Authora.Infrastructure --startup-project src/Authora.Api
   ```
3. Read only the new `<timestamp>_<Name>.cs`, never the `.Designer.cs` or the model snapshot. Check:
   - Existing rows: new required columns need a sensible default or a data update.
   - No unintended drops; EF turns some renames into drop and create.
   - `Down` reverts `Up`.
4. Wrong result, and the migration is new in this working tree? Undo it with the command below, fix the model and add it again. Never change a migration that is already committed.
   ```sh
   dotnet ef migrations remove --project src/Authora.Infrastructure --startup-project src/Authora.Api
   ```
   If it cannot reach the database, or reports that the migration was already applied, stop and tell the user.
5. Check that nothing is missing (CI does the same):
   ```sh
   dotnet ef migrations has-pending-model-changes --project src/Authora.Infrastructure --startup-project src/Authora.Api
   ```
6. Run `*MigrationTests`, plus `*RestrictedDatabaseUserTests` for new tables.
7. If the previous release cannot run on the new schema, say so in `CHANGELOG.md`.

Do not run `database update` on the local database unless the user asks; mention that it is needed before the next local start:
```sh
dotnet ef database update --project src/Authora.Infrastructure --startup-project src/Authora.Api
```
