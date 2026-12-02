namespace AdAstra.Application;

/// <summary>
/// An error explained for a person, not a programmer: what happened, why, and what to do about it.
/// The error page (shared-error-page) shows these three parts; the technical details go to the log.
/// </summary>
public sealed record UserFacingProblem(string What, string Why, string Fix);
