using AdAstra.Application.Assessments;
using Xunit;

namespace AdAstra.UnitTests.Application;

/// <summary>
/// P05-F08 / F-TCH-10 (s82): one student's window and time limit after their accommodation. Reading (s82 decision): extra
/// minutes lengthen a timed class's limit AND move the class's closing time, so the extra time can always be used; an own
/// opening or closing time replaces the class's for that student (an own closing time is taken as given, not moved again).
/// </summary>
[Trait("Category", "Fast")]
public sealed class AccommodationRulesTests
{
    private static DateTime At(int day, int hour, int minute = 0) => new(2026, 12, day, hour, minute, 0, DateTimeKind.Utc);

    private static readonly ScheduleEntry TimedExam = new(1, At(10, 13), At(10, 15), 90);

    [Fact]
    public void A_student_with_thirty_extra_minutes_gets_two_hours_and_the_closing_time_moves_by_thirty_minutes()
    {
        var mine = AccommodationRules.Effective(TimedExam, new(7, 30, null, null));

        Assert.Equal(new EffectiveWindow(At(10, 13), At(10, 15, 30), 120), mine);
    }

    [Fact]
    public void Without_an_accommodation_the_student_gets_the_classs_window()
    {
        Assert.Equal(new EffectiveWindow(At(10, 13), At(10, 15), 90), AccommodationRules.Effective(TimedExam, null));
    }

    [Fact]
    public void An_own_window_replaces_the_classs_and_its_closing_time_is_not_moved_by_the_extra_minutes()
    {
        var mine = AccommodationRules.Effective(TimedExam, new(7, 30, At(11, 13), At(11, 16)));

        Assert.Equal(new EffectiveWindow(At(11, 13), At(11, 16), 120), mine);
    }

    [Fact]
    public void Each_end_of_an_own_window_replaces_only_that_end()
    {
        Assert.Equal(new EffectiveWindow(At(10, 14), At(10, 15), 90), AccommodationRules.Effective(TimedExam, new(7, 0, At(10, 14), null)));
        Assert.Equal(new EffectiveWindow(At(10, 13), At(10, 17), 90), AccommodationRules.Effective(TimedExam, new(7, 0, null, At(10, 17))));
    }

    [Fact]
    public void On_an_untimed_assignment_extra_minutes_only_move_the_deadline()
    {
        var assignment = new ScheduleEntry(1, null, At(12, 23, 59), null);

        Assert.Equal(new EffectiveWindow(null, At(13, 23, 59), null), AccommodationRules.Effective(assignment, new(7, 1440, null, null)));
    }

    [Fact]
    public void A_class_that_never_closes_still_never_closes_but_its_limit_grows()
    {
        var open = new ScheduleEntry(1, null, null, 60);

        Assert.Equal(new EffectiveWindow(null, null, 75), AccommodationRules.Effective(open, new(7, 15, null, null)));
    }
}
