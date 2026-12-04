namespace AdAstra.Application.Import;

/// <summary>What importing one row would do (preview) or did (confirm).</summary>
public enum ImportRowOutcome
{
    /// <summary>No account has this student number: make a student account and enrol it.</summary>
    CreateAndEnrol,

    /// <summary>An active student account exists: only enrol it (name and password are not touched).</summary>
    EnrolExisting,

    /// <summary>The student is already in this section: nothing to do.</summary>
    AlreadyEnrolled,

    /// <summary>The row can't be imported; see <see cref="ImportRowPreview.Error"/>. Error rows are skipped.</summary>
    Error,
}

public enum ImportRowError
{
    MissingNumber,
    MissingName,

    /// <summary>The number isn't a valid username (<see cref="Accounts.UsernameRule"/>).</summary>
    InvalidUsername,

    /// <summary>An earlier row in the file has the same number (letter case ignored); the first one is used.</summary>
    DuplicateInFile,

    /// <summary>An account with this number exists but is not a student (for example a teacher).</summary>
    ExistingNotAStudent,

    ExistingDeactivated,
}

/// <summary>Why the whole import was refused. A refusal changes nothing and writes no audit row.</summary>
public enum ImportError
{
    SectionNotFound,

    /// <summary>The section's term is archived, so it is read-only (F-ADM-04).</summary>
    TermArchived,

    /// <summary>No row can be imported (an empty list, or every row is an error).</summary>
    NothingToImport,
}

public sealed record ImportRowPreview(ClassListRow Row, ImportRowOutcome Outcome, ImportRowError? Error);

public sealed record ImportPreview(long SectionId, IReadOnlyList<ImportRowPreview> Rows)
{
    public int ToCreate => Rows.Count(r => r.Outcome == ImportRowOutcome.CreateAndEnrol);

    public int ToEnrolExisting => Rows.Count(r => r.Outcome == ImportRowOutcome.EnrolExisting);

    public int AlreadyEnrolled => Rows.Count(r => r.Outcome == ImportRowOutcome.AlreadyEnrolled);

    public int Errors => Rows.Count(r => r.Outcome == ImportRowOutcome.Error);
}

public sealed record ImportPreviewResult(ImportError? Error, ImportPreview? Preview);

/// <summary>A new account and its app-made temporary password. Shown once; never stored, audited or logged.</summary>
public sealed record IssuedAccount(string Username, string DisplayName, string TemporaryPassword);

public sealed record ImportResult(ImportError? Error, IReadOnlyList<IssuedAccount> Issued, int Created, int Enrolled, IReadOnlyList<ImportRowPreview> Skipped)
{
    public static ImportResult Refused(ImportError error) => new(error, [], 0, 0, []);
}
