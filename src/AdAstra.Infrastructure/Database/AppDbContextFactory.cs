using AdAstra.Application.Data;

namespace AdAstra.Infrastructure.Database;

/// <summary>
/// Makes one new <see cref="AdAstraDbContext"/> per call for the app's database file (P04-05). Registered as a singleton;
/// each service operation does <c>using var db = factory.Create();</c> and disposes it at the end.
/// A context is cheap to create (the model is built once per process and cached by EF Core).
/// </summary>
public sealed class AppDbContextFactory(string databaseFile) : IAppDbContextFactory
{
    public IAppDbContext Create() => AdAstraDbContext.ForFile(databaseFile);
}
