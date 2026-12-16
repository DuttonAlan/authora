---
paths:
  - "src/Authora.Core/Application/**"
  - "src/Authora.Api/**/*.cs"
---

# Errors

- Admin API: throw `NotFoundException` (404), `ForbiddenException` (403), `ConflictException` (409) or `DomainValidationException` (400). `ProblemDetailsExceptionHandler` maps them, plus unique-violation and concurrency `DbUpdateException`s to 409 and text PostgreSQL rejects (U+0000) to 400.
- `InvalidOperationException` and `ArgumentException` are intentionally not mapped and stay 500. Don't throw them for business-rule violations.
- OAuth endpoints (`/oauth/*`): throw `OAuthException` with codes from `OAuthErrors`. Responses use the RFC shape `{"error", "error_description"}`, not ProblemDetails.
