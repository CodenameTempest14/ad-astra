namespace AdAstra.Application;

/// <summary>Outcome of opening and migrating the database at start-up. Never an exception: the app decides what to show.</summary>
public sealed record DatabaseInitResult(bool Success, UserFacingProblem? Problem)
{
    public static DatabaseInitResult Ok() => new(true, null);
    public static DatabaseInitResult Failed(UserFacingProblem problem) => new(false, problem);
}

public interface IDatabaseInitializer
{
    /// <summary>Creates the database file if needed and brings it to the latest schema. Safe to call on every start.</summary>
    DatabaseInitResult Initialize();
}
