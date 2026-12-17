namespace AdAstra.Application.Network;

/// <summary>
/// What a lab PC's results package carries back to the teacher's PC on a USB stick (F-PLT-03, D-050, P06-18, s115): every
/// offline attempt of ONE assessment package taken on ONE lab PC. The teacher's PC imports it and grades the Submit presses
/// with the hidden tests, like network submissions (P06-19). It travels towards the teacher, so it is not a host answer
/// (<see cref="IHostResponse"/>): it holds the students' code and nothing of the hidden tests, which never left the teacher's PC.
/// <para>All times are the LAB PC's clock (UTC). The import shows them to the teacher; it does not trust them blindly.</para>
/// </summary>
/// <param name="ResultsId">New for every export; the key of this file is derived with it, and an import run twice can tell.</param>
/// <param name="AssessmentPackageId">The assessment package the exam was taken from (<see cref="AssessmentPackage.PackageId"/>).</param>
/// <param name="LabPc">The lab PC's name, as the person exporting gave it (normally the Windows computer name).</param>
public sealed record ResultsPackage(
    Guid ResultsId,
    Guid AssessmentPackageId,
    long AssessmentId,
    long SectionId,
    string LabPc,
    DateTime ExportedUtc,
    IReadOnlyList<OfflineAttemptResult> Attempts);

/// <summary>
/// One student's offline attempt as the lab PC kept it (P06-17).
/// <para><paramref name="StartedUtc"/> and <paramref name="DeadlineUtc"/> come from the attempt's record. Both are null
/// when the record was missing or damaged at export while drafts or presses were still there (s114 decision 8); a press
/// dated before <paramref name="StartedUtc"/> shows that the attempt was started again (P06-19 flags both).</para>
/// </summary>
/// <param name="Username">As the student typed it, trimmed and in lower case; the import matches it to the class.</param>
public sealed record OfflineAttemptResult(
    string Username,
    DateTime? StartedUtc,
    DateTime? DeadlineUtc,
    IReadOnlyList<OfflineDraft> Drafts,
    IReadOnlyList<OfflineSubmission> Submissions);

/// <summary>The latest draft of one question.</summary>
public sealed record OfflineDraft(int QuestionPosition, string Code);

/// <summary>One Submit press, in the order pressed; the import counts it once by its idempotency key.</summary>
public sealed record OfflineSubmission(long Sequence, int QuestionPosition, string Code, Guid IdempotencyKey, DateTime SubmittedUtc);
