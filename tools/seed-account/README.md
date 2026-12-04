# tools/seed-account/

Test helper: creates `adastra.db` in a throwaway data folder with one administrator, hashed by the real PBKDF2 hasher through the real `AuthenticationService`. `tests/ui-visual/scripts/app-login.mjs` uses it to sign in through the real window.

```
dotnet run --project tools/seed-account -- <data folder> <username> <password> [themeId]
```

Not part of `AdAstra.slnx` and never shipped. Placeholder accounts only; the password is on the command line, so never use a real one.
