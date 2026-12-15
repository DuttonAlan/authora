---
paths:
  - "src/Authora.Core/Application/**"
  - "src/Authora.Infrastructure/Auditing/**"
  - "src/Authora.Infrastructure/Persistence/AuditLog.cs"
---

# Audit log

- Every state-changing service records an event through `IAuditLog` (`AuditEventTypes`, `AuditEntry.ForUser(...)` etc.).
- `Record` stages the event in the request's DbContext, so it is committed atomically with the change. Call it right before the repository saves, after early returns for no-ops.
- `RecordNowAsync` saves immediately in its own DbContext. Use it for failed sign-ins and token reuse.
- The actor (User, Client, IP) comes from `IAuditActorAccessor`. Never put secrets in `Details`.
- `AuditChainSealer` (background) seals committed events into the insert-only hash chain `audit.chain`. `AuditChainHash` defines the hashed fields: a new `AuditEvent` field must be added there, which breaks existing chains.
