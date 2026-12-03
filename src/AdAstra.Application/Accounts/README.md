# src/AdAstra.Application/Accounts

Account rules that services use (Phase 4). Interfaces here, implementations in Infrastructure.

- `IPasswordHasher.cs` — `IPasswordHasher` and `PasswordVerification` (Failed / Succeeded / SucceededButRehash), P04-02, D-037. Implemented by `AdAstra.Infrastructure/Security/Pbkdf2PasswordHasher.cs`.
