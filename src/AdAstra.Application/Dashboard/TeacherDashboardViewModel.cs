using AdAstra.Application.Accounts;
using AdAstra.Domain;

namespace AdAstra.Application.Dashboard;

/// <summary>
/// P05-UI-02: the state of the teacher dashboard screen, kept out of the Razor file so it is tested without a browser. The
/// SERVICE is the authority (it checks the permissions); this class turns a refusal into a notice instead of an error page,
/// and supplies the signed-in name and the PC's time zone. One instance per visit (registered transient).
/// A student also lands on "/" after signing in (until the P07 student workspace exists): the service refuses them like
/// anyone else, but the screen shows a neutral placeholder instead of the red notice (s86 code review #1, owner approved).
/// </summary>
public sealed class TeacherDashboardViewModel(TeacherDashboardService service, ICurrentSession session, TimeProvider clock)
{
    public const string NotAllowedMessage = "You are not allowed to see the teacher dashboard.";
    public const string StudentTitle = "Your assessments are not here yet";
    public const string StudentSubtitle = "The student workspace arrives in a later version of Ad Astra.";

    /// <summary>True when the service refused someone who is not a student (nobody signed in). The page shows a notice.</summary>
    public bool AccessDenied { get; private set; }

    /// <summary>True when the service refused a signed-in account that holds neither the Teacher nor the Administrator role.
    /// The page shows the neutral student placeholder.</summary>
    public bool IsStudent { get; private set; }

    /// <summary>Null until <see cref="LoadAsync"/> succeeded.</summary>
    public TeacherDashboard? Dashboard { get; private set; }

    public string DisplayName => session.User?.DisplayName ?? "";

    /// <summary>The PC's own time zone: windows are stored in UTC and shown in local time.</summary>
    public TimeZoneInfo Zone => clock.LocalTimeZone;

    public async Task LoadAsync()
    {
        try
        {
            Dashboard = await service.GetAsync(session.Actor);
            AccessDenied = false;
            IsStudent = false;
        }
        catch (NotAuthorizedException)
        {
            Dashboard = null;
            var roles = session.User?.Roles;
            IsStudent = roles is not null && !roles.Contains(Role.Teacher) && !roles.Contains(Role.Administrator);
            AccessDenied = !IsStudent;
        }
    }
}
