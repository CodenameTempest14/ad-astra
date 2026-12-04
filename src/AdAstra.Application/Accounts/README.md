# src/AdAstra.Application/Accounts

Account rules that services use (Phase 4). Interfaces here, implementations in Infrastructure.

- `IPasswordHasher.cs` — `IPasswordHasher` and `PasswordVerification` (Failed / Succeeded / SucceededButRehash), P04-02, D-037. Implemented by `AdAstra.Infrastructure/Security/Pbkdf2PasswordHasher.cs`.
- `AccountRules.cs` — `PasswordPolicy` (D-041: minimum length from System Settings, never below 8; upper, lower, digit, special; reports every unmet rule) and `UsernameRule` (ASCII letters, digits, `.` `_` `-`, up to 100; owner, s39). P04-03.
- `AuthenticationService.cs` + `AuthenticationResults.cs` — P04-03 sign-in (one `SignInResult.Failed` for every reason, D-042; lockout 5 → 15 min; rehash; audit rows), first administrator (D-038), change password. Registered as a singleton in `App.xaml.cs`; it opens one short-lived context per call.
- `Authorization.cs` — P04-03a/04: `Permission`, `RoleRules` (D-007 combinations, role → permission table), `Actor`, `NotAuthorizedException`, `ICurrentSession`/`CurrentSession`, `Guard` (permission check + `Refused` audit row) and `AccountAdministrationService` (change roles, deactivate, reactivate; last active administrator protected). Registered in `App.xaml.cs`.
