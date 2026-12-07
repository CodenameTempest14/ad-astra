namespace AdAstra.Application.Import;

/// <summary>The cells of a chosen file, or a <see cref="Problem"/> in what / why / fix words when the file can't be read at all.</summary>
public sealed record ClassListFileResult(RawTable? Table, UserFacingProblem? Problem);

/// <summary>Limits on a class-list file (DATABASE.md §3.4 item 4, owner-confirmed s54).</summary>
public static class ClassListFileLimits
{
    /// <summary>5 MB: far above a 2000-row list in either format, small enough to read into memory.</summary>
    public const long MaxBytes = 5L * 1024 * 1024;
}

/// <summary>
/// F-ADM-03, D-039: turns a chosen file (.csv / .txt / .xlsx) into a <see cref="RawTable"/> for <see cref="ClassListInterpreter"/>. The
/// file's name decides the format; .xls and anything else is refused. Never throws for a bad file: a damaged or oversized file is a
/// <see cref="ClassListFileResult.Problem"/>. Implemented in Infrastructure (ClosedXML lives there).
/// </summary>
public interface IClassListFileReader
{
    Task<ClassListFileResult> ReadAsync(string fileName, Stream content, CancellationToken cancellationToken = default);
}
