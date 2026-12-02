namespace AdAstra.Application;

/// <summary>What went wrong at start-up (for example the database could not be opened) and where the log is.
/// The error page (shared-error-page) shows <see cref="Problem"/> and <see cref="LogFolder"/>.</summary>
public sealed record StartupProblem(UserFacingProblem Problem, string LogFolder);

/// <summary>Registered once when the app starts. <see cref="Problem"/> stays null on a good start; when start-up fails the
/// window still opens and the root component shows the error page instead of the app.</summary>
public sealed class StartupState
{
    public StartupProblem? Problem { get; set; }
}
