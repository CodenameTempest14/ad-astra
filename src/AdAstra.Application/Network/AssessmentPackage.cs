using AdAstra.Domain;

namespace AdAstra.Application.Network;

/// <summary>
/// What an assessment package carries to a lab PC on a USB stick (F-PLT-03, D-050, P06-16): one published assessment as
/// one class takes it. It is a student-facing message like any host answer, so it implements <see cref="IHostResponse"/>:
/// the shape half and the sentinel half of the hidden-data contract (D-049) both cover it. Its questions are built by
/// <see cref="StudentProjection.Question"/>, the same filter as an attempt over the network, so a hidden test leaves the
/// teacher's PC as a number and nothing else; the reference solution is never read.
/// <para>No student is named in it: who takes the exam offline is settled at import (P06-17 / P06-19). Accommodations
/// (extra time per student) are not carried either: the package holds the class's own window and time limit.</para>
/// </summary>
/// <param name="PackageId">Made at export; the results packages of this exam name it (P06-18).</param>
/// <param name="ClassName">Subject code and section name, e.g. "CS101 BSIT-1A", so the lab PC can show which class it is for.</param>
public sealed record AssessmentPackage(
    Guid PackageId,
    DateTime ExportedUtc,
    long AssessmentId,
    long SectionId,
    string ClassName,
    string Title,
    string Instructions,
    AssessmentMode Mode,
    DateTime? OpensUtc,
    DateTime? ClosesUtc,
    int? TimeLimitMinutes,
    int? MaxSubmissions,
    int? MaxRunsPerQuestion,
    IReadOnlyList<AttemptQuestion> Questions) : IHostResponse;
