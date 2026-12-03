namespace AdAstra.Domain;

// Moved from AdAstra.Infrastructure/Database/Entities.cs in P04-05: entities live in the Domain layer, their
// table mapping (names, keys, lengths) stays in AdAstraDbContext. Same tables, same columns: no migration needed.

/// <summary>Key/value facts about the database itself (for example which app version created it).</summary>
public sealed class SchemaInfo
{
    public required string Key { get; set; }
    public required string Value { get; set; }
}

/// <summary>A small log of things that happened to the app (start-ups, migrations). Account events go to AuditEvents (P04-08).</summary>
public sealed class AppEvent
{
    public long Id { get; set; }
    public DateTime OccurredUtc { get; set; }
    public required string Kind { get; set; }
    public required string Message { get; set; }
}
