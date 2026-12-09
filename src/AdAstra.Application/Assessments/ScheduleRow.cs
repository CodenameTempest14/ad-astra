namespace AdAstra.Application.Assessments;

/// <summary>Where a message on the Classes and schedule tab goes: under the class's name, or under one of its three fields.</summary>
public enum ScheduleField { Class, Opens, Closes, TimeLimit }

/// <summary>
/// P05-F07 (s80): one class on the editor's "Classes and schedule" tab. <see cref="Opens"/> and <see cref="Closes"/> are what the
/// browser's date-time field holds: local time as "yyyy-MM-ddTHH:mm", empty for none. <see cref="TimeLimit"/> is in minutes, empty
/// for untimed. A <see cref="Locked"/> class (its term is archived) is shown and kept, never changed (the service refuses a change).
/// </summary>
public sealed class ScheduleRow
{
    internal sealed record State(bool Given, string? Opens, string? Closes, decimal? TimeLimit);

    public required long SectionId { get; init; }

    /// <summary>"CS101 · BSCS 1-A".</summary>
    public required string Name { get; init; }

    public required string TermName { get; init; }

    public required bool Locked { get; init; }

    public bool Given { get; set; }
    public string? Opens { get; set; }
    public string? Closes { get; set; }
    public decimal? TimeLimit { get; set; }

    internal State Saved { get; set; } = new(false, null, null, null);

    internal State Current => new(Given, Opens, Closes, TimeLimit);

    internal void Restore()
    {
        (Given, Opens, Closes, TimeLimit) = (Saved.Given, Saved.Opens, Saved.Closes, Saved.TimeLimit);
    }
}
