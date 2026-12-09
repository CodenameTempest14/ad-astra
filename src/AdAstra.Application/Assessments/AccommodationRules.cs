namespace AdAstra.Application.Assessments;

/// <summary>One student's window and time limit after their accommodation (F-TCH-10). Null = open at once / never closes / untimed.</summary>
public sealed record EffectiveWindow(DateTime? OpensUtc, DateTime? ClosesUtc, int? TimeLimitMinutes);

/// <summary>
/// P05-F08 / F-TCH-10: the one answer to "when may this student work, and for how long?", so P07's timer and the teacher's
/// screens agree. Pure: no caller until P07.
/// </summary>
public static class AccommodationRules
{
    public static EffectiveWindow Effective(ScheduleEntry classWindow, AccommodationEntry? accommodation)
    {
        ArgumentNullException.ThrowIfNull(classWindow);
        if (accommodation is null) return new(classWindow.OpensUtc, classWindow.ClosesUtc, classWindow.TimeLimitMinutes);

        var extra = accommodation.ExtraMinutes;
        // An own closing time is taken as given; otherwise the class's closing time moves by the extra minutes, so a student
        // who starts at the last moment can still use them. A class that never closes stays open.
        var closes = accommodation.ClosesUtc ?? classWindow.ClosesUtc?.AddMinutes(extra);
        // An untimed class stays untimed: extra minutes then only move the deadline.
        var limit = classWindow.TimeLimitMinutes + extra;
        return new(accommodation.OpensUtc ?? classWindow.OpensUtc, closes, limit);
    }
}
