using System.Globalization;
using AdAstra.Domain;

namespace AdAstra.Application.Dashboard;

/// <summary>
/// The words of the teacher dashboard (P05-UI-02), kept out of the Razor file so they are tested without a browser.
/// Every sentence comes back as ONE string (s56/s57 lesson: text split over several nodes is drawn differently by Chromium
/// and WebView2). Numbers and dates use the invariant culture, so the screen reads the same on every lab PC; times are
/// stored in UTC and shown in the PC's own time zone.
/// </summary>
public static class DashboardText
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public static string Greeting(string displayName) => $"Welcome back, {displayName}";

    public static string Assessments(int drafts, int published) =>
        drafts == 0 && published == 0
            ? "No assessments yet."
            : string.Create(Invariant, $"Assessments: {drafts} draft{(drafts == 1 ? "" : "s")}, {published} published.");

    public static string Students(int count) => count switch
    {
        0 => "No students yet",
        1 => "1 student",
        _ => string.Create(Invariant, $"{count:N0} students"),
    };

    public static string State(WindowState state) => state == WindowState.Running ? "Open now" : "Upcoming";

    public static string Mode(AssessmentMode mode) => mode.ToString();

    /// <summary>"Closes 7 Dec 2026, 17:00", "No closing time" or "Opens 9 Dec 2026, 07:30", in <paramref name="zone"/>.</summary>
    public static string When(DashboardWindow window, TimeZoneInfo zone) => window.State switch
    {
        WindowState.Upcoming => "Opens " + Local(window.OpensUtc!.Value, zone),
        _ when window.ClosesUtc is null => "No closing time",
        _ => "Closes " + Local(window.ClosesUtc.Value, zone),
    };

    // SQLite gives the time back without a kind: it was written as UTC, so it is read as UTC.
    private static string Local(DateTime utc, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone).ToString("d MMM yyyy, HH:mm", Invariant);
}
