namespace AdAstra.Application.Assessments;

/// <summary>Where a message on the Accommodations tab goes: under the student's name, or under one of their three fields.</summary>
public enum AccommodationField { Student, ExtraMinutes, Opens, Closes }

/// <summary>
/// P05-F08 editor half (s83): one student on the editor's "Accommodations" tab. <see cref="Opens"/> and <see cref="Closes"/> are
/// what the browser's date-time field holds: local time as "yyyy-MM-ddTHH:mm", empty for "the class's own time".
/// <see cref="ExtraMinutes"/> empty means none. A student no longer in a class the assessment is given to is
/// <see cref="Locked"/>: shown and kept as it is, never changed (the service refuses a change), only removed.
/// </summary>
public sealed class AccommodationRow
{
    internal sealed record State(decimal? ExtraMinutes, string? Opens, string? Closes);

    public required long StudentUserId { get; init; }

    /// <summary>"Ana Reyes · s-ana".</summary>
    public required string Name { get; init; }

    /// <summary>False once the student has left every class the assessment is given to.</summary>
    public bool InClass { get; set; } = true;

    public bool Locked => !InClass;

    public decimal? ExtraMinutes { get; set; }
    public string? Opens { get; set; }
    public string? Closes { get; set; }

    /// <summary>Null for a row added since the last load or save.</summary>
    internal State? Saved { get; set; }

    internal State Current => new(ExtraMinutes, Opens, Closes);

    internal void Restore()
    {
        if (Saved is { } s) (ExtraMinutes, Opens, Closes) = (s.ExtraMinutes, s.Opens, s.Closes);
    }
}
