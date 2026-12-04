using AdAstra.Application.Accounts;
using AdAstra.Infrastructure.Database;
using AdAstra.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

// Usage: dotnet run --project tools/seed-account -- <data folder> <username> <password> [themeId]
// Creates adastra.db in the folder (migrating it), adds the first administrator through the real AuthenticationService (so the
// password is hashed by the real PBKDF2 hasher and the audit row is written), and optionally sets the account's theme.
// Placeholder accounts only. The password goes on the command line of a throwaway test folder: never use a real one.
if (args.Length < 3)
{
    Console.Error.WriteLine("usage: seed-account <data folder> <username> <password> [themeId]");
    return 2;
}

var (folder, username, password) = (args[0], args[1], args[2]);
Directory.CreateDirectory(folder);
var file = Path.Combine(folder, "adastra.db");
var init = new DatabaseInitializer(file, NullLogger<DatabaseInitializer>.Instance).Initialize();
if (!init.Success) { Console.Error.WriteLine("database: " + init.Problem?.What); return 1; }

var factory = new AppDbContextFactory(file);
var clock = TimeProvider.System;
var service = new AuthenticationService(factory, new Pbkdf2PasswordHasher(), clock, new Guard(factory, clock));
var created = await service.CreateFirstAdministratorAsync(username, "Seed Admin", password);
if (!created.Succeeded) { Console.Error.WriteLine("create: " + created.Error); return 1; }

if (args.Length > 3)
{
    using var db = factory.Create();
    var user = await db.Users.SingleAsync(u => u.Username == username);
    user.ThemeId = args[3];
    await db.SaveChangesAsync();
}

Console.WriteLine($"seeded {username} in {file}");
return 0;
