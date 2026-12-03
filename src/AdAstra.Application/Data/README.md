# AdAstra.Application/Data

The data-access contract for application services (P04-05, PHASE_PLAN.md point 2).

- `IAppDbContext.cs` — `IAppDbContext` (the DbSets a service may use, `SaveChanges`, `Database` for explicit transactions) and `IAppDbContextFactory`.

Pattern: `using var db = factory.Create();` per service operation; LINQ only (values always parameterised); several rows = one `SaveChanges` or an explicit transaction; no generic repository. The implementation is `AdAstra.Infrastructure/Database/AppDbContextFactory.cs`. New entities (P04-01 Users, …) add their DbSet here and their mapping in `AdAstraDbContext`.
