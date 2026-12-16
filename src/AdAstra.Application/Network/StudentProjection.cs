using AdAstra.Application.Assessments;
using AdAstra.Domain;

namespace AdAstra.Application.Network;

/// <summary>
/// The one way the host turns stored assessment rows into what a student receives (D-049). It reads only the frozen
/// copy made at publish (D-044) and sends tests through <see cref="TestCaseVisibility.ForStudent(IEnumerable{AssessmentTestCase})"/>,
/// so a hidden test leaves the host as a number and nothing else. No reference solution is read here at all.
/// </summary>
public static class StudentProjection
{
    /// <summary>One question of a published assessment, as the student gets it.</summary>
    public static AttemptQuestion Question(AssessmentQuestion row, IEnumerable<AssessmentTestCase> tests)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(tests);
        return new AttemptQuestion(row.Position, row.Points, row.FrozenTitle ?? "", row.FrozenLanguage ?? "",
            StatementRenderer.ToHtml(row.FrozenStatement), row.FrozenStarterCode ?? "", TestCaseVisibility.ForStudent(tests));
    }

    /// <summary>
    /// The attempt as the student gets it. Only a published or closed assessment has a frozen copy; a draft is refused
    /// (a service that starts an attempt on a draft is a bug, not a student's problem).
    /// </summary>
    public static AttemptResponse Attempt(
        Assessment assessment,
        long attemptId,
        DateTime startedUtc,
        DateTime? deadlineUtc,
        byte[] draftKey,
        IEnumerable<AssessmentQuestion> rows,
        ILookup<long, AssessmentTestCase> testsByRow)
    {
        ArgumentNullException.ThrowIfNull(assessment);
        ArgumentNullException.ThrowIfNull(draftKey);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(testsByRow);
        if (assessment.Status == AssessmentStatus.Draft)
            throw new InvalidOperationException($"Assessment {assessment.Id} is a draft: it has no frozen copy a student may receive.");

        var questions = rows.Where(r => r.AssessmentId == assessment.Id).OrderBy(r => r.Position)
            .Select(r => Question(r, testsByRow[r.Id])).ToList();
        return new AttemptResponse(attemptId, assessment.Id, assessment.Title, assessment.Instructions, assessment.Mode,
            startedUtc, deadlineUtc, assessment.MaxSubmissions, assessment.MaxRunsPerQuestion, questions,
            System.Buffers.Text.Base64Url.EncodeToString(draftKey));
    }
}
