namespace AdAstra.Infrastructure.Database;

/// <summary>Key/value facts about the database itself (for example which app version created it).</summary>
public sealed class SchemaInfo
{
    public required string Key { get; set; }
    public required string Value { get; set; }
}

/// <summary>A small log of things that happened to the app (start-ups, migrations). Real tables arrive in Phase 4.</summary>
public sealed class AppEvent
{
    public long Id { get; set; }
    public DateTime OccurredUtc { get; set; }
    public required string Kind { get; set; }
    public required string Message { get; set; }
}
