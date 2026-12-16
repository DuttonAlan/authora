---
paths:
  - "src/Authora.Core/**"
---

# Authora.Core

- `Domain/`: rich entities (`User`, `Client`, `ApiRole`, `Grant`, tokens, …) created through static `Create(...)` factories and changed through methods (`client.Enable()`). Invalid input throws `DomainValidationException`. `UtcGuard` checks that timestamps are UTC.
- `Application/<Area>/<UseCase>/`: one service class per use case (`EnableClientService`) with a single `ExecuteAsync`, plus its `*Request`/`*Response` records. Register each service in `ServiceCollectionExtensions.cs`.
- `Abstractions/`: repository and security interfaces (`I*Repository`, `ISecretHasher`, `ISigningKeyProvider`, `ITransaction`), implemented in Infrastructure.
- Logging: source-generated `[LoggerMessage]` extensions in per-area `*Log.cs` classes with unique EventIds per area (`ClientLog` uses 40xx). The ranges are listed in `docs/reference/log-events.md`.
- Options classes are bound in `Program.cs` with `ValidateOnStart()` and validated by `IValidateOptions<T>` validators registered via `TryAddEnumerable`.
