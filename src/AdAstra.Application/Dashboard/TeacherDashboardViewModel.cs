using AdAstra.Application.Accounts;

namespace AdAstra.Application.Dashboard;

/// <summary>
/// P05-UI-02: the state of the teacher dashboard screen, kept out of the Razor file so it is tested without a browser. The
/// SERVICE is the authority (it checks the permissions); this class turns a refusal into a notice instead of an error page,
/// and supplies the signed-in name and the PC's time zone. One instance per visit (registered transient).
/// </summary>
public sealed class TeacherDashboardViewModel(TeacherDashboardService service, ICurrentSession session, TimeProvider clock)
{
    public const string NotAllowedMessage = "You are not allowed to see the teacher dashboard.";

    /// <summary>True when the service refused (a student account, or nobody signed in). The page shows a notice instead.</summary>
    public bool AccessDenied { get; private set; }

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
        }
        catch (NotAuthorizedException)
        {
            Dashboard = null;
            AccessDenied = true;
        }
    }
}
