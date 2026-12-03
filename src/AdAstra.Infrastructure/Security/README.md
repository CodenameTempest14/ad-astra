# src/AdAstra.Infrastructure/Security

Security code that needs .NET cryptography.

- `Pbkdf2PasswordHasher.cs` — D-037: PBKDF2-HMAC-SHA256, 600,000 iterations, 16-byte salt, 32-byte hash, stored as `PBKDF2-SHA256$iter$salt$hash`; fixed-time compare; NFKC normalisation; a damaged stored value fails without throwing. Tests: `tests/AdAstra.UnitTests/Infrastructure/Pbkdf2PasswordHasherTests.cs` (RFC 7914 §11 vectors). Registered as a singleton in `App.xaml.cs`.
