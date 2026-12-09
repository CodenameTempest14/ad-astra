using AdAstra.Application.Accounts;
using AdAstra.Application.Dashboard;
using AdAstra.IntegrationTests.Academic;
using Xunit;

namespace AdAstra.IntegrationTests.Dashboard;

/// <summary>P05-UI-02: the dashboard screen's state against the REAL service and a real SQLite file, without a browser.</summary>
[Trait("Category", "Integration")]
public sealed class TeacherDashboardViewModelTests : IDisposable
{
    private readonly AcademicTestBed _bed = new();
    private readonly CurrentSession _session = new();

    public void Dispose() => _bed.Dispose();

    private TeacherDashboardViewModel NewViewModel()
    {
        var guard = new Guard(_bed.Factory, _bed.Clock);
        return new(new TeacherDashboardService(_bed.Factory, guard, _bed.MyClasses, _bed.Clock), _session, _bed.Clock);
    }

    private void SignIn(Actor actor) =>
        _session.SignIn(new SignedInUser(actor.UserId, "someone", "Sample Teacher", actor.Roles, false));

    [Fact]
    public async Task A_signed_in_teacher_gets_their_dashboard_their_name_and_the_pc_time_zone()
    {
        var admin = _bed.Admin();
        var teacher = _bed.Teacher();
        var ids = await _bed.BuildBasicAsync(admin);
        Assert.True((await _bed.Service.AssignTeacherAsync(admin, ids.Section, teacher.UserId)).Succeeded);
        SignIn(teacher);
        var vm = NewViewModel();

        await vm.LoadAsync();

        Assert.False(vm.AccessDenied);
        Assert.Equal("BSCS 1-A", Assert.Single(vm.Dashboard!.Classes).Name);
        Assert.Equal("Sample Teacher", vm.DisplayName);
        Assert.Same(_bed.Clock.LocalTimeZone, vm.Zone);
    }

    [Fact]
    public async Task A_student_gets_the_neutral_placeholder_not_the_refusal_and_no_data()
    {
        // s86 code review #1: a student signs in, lands on "/" and must not meet the red "not allowed" notice (P4 showed a
        // placeholder there). The service still refuses: no data reaches the screen.
        SignIn(_bed.Student());
        var vm = NewViewModel();

        await vm.LoadAsync();

        Assert.True(vm.IsStudent);
        Assert.False(vm.AccessDenied);
        Assert.Null(vm.Dashboard);
    }

    [Fact]
    public async Task A_teacher_is_never_shown_the_student_placeholder()
    {
        var admin = _bed.Admin();
        SignIn(admin);
        var vm = NewViewModel();

        await vm.LoadAsync();

        Assert.False(vm.IsStudent);
        Assert.NotNull(vm.Dashboard);
    }

    [Fact]
    public async Task Nobody_signed_in_gets_the_notice_too()
    {
        var vm = NewViewModel();

        await vm.LoadAsync();

        Assert.True(vm.AccessDenied);
        Assert.False(vm.IsStudent);
        Assert.Equal("", vm.DisplayName);
    }
}
