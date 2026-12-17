using System.Globalization;
using AdAstra.Application.Accounts;
using AdAstra.Application.Data;
using AdAstra.Domain;
using Microsoft.EntityFrameworkCore;

namespace AdAstra.Application.Network;

/// <summary>Why an export was refused.</summary>
public enum PackageExportError
{
    /// <summary>No such assessment or class, another teacher's assessment, or a class the assessment is not given to.</summary>
    NotFound,

    /// <summary>The assessment is a draft (no frozen copy) or closed (no exam to take).</summary>
    NotPublished,

    /// <summary>The passphrase is shorter than <see cref="PackageFile.MinPassphraseLength"/>.</summary>
    PassphraseTooShort,
}

/// <summary>The exported file, or why there is none.</summary>
/// <param name="FileName">A suggested name for the file on the USB stick: "{title} - {class}.adastra-exam".</param>
public sealed record PackageExportResult(PackageExportError? Error, byte[]? File, Guid? PackageId, string? FileName)
{
    public bool Succeeded => Error is null;

    public static PackageExportResult Refused(PackageExportError error) => new(error, null, null, null);
}

/// <summary>
/// The teacher's side of the USB fallback (F-PLT-03, D-050; P06-16, s113): one published assessment, as one class takes it,
/// sealed into an encrypted package (<see cref="PackageFile"/>) for lab PCs that cannot reach the host. Rules:
/// <list type="bullet">
/// <item><see cref="Permission.ManageAssessments"/>, checked first; the owner's own assessment only. Another teacher's, a
/// missing one, a missing class and a class the assessment is not given to all answer NotFound (ids do not leak).</item>
/// <item>Published only: a draft has no frozen copy and a closed exam is over (NotPublished).</item>
/// <item>The questions come from the frozen copy through <see cref="StudentProjection.Question"/>, the same filter as the
/// network route, so a hidden test leaves as a count and the reference solution is never read.</item>
/// <item>The class's own window and time limit go in; no student and no accommodation does (settled at import, P06-19).</item>
/// <item>One <c>PackageExported</c> audit row: assessment title, class and package id. The passphrase is never stored,
/// logged or audited; a refusal writes nothing.</item>
/// </list>
/// </summary>
public sealed class PackageExportService(IAppDbContextFactory factory, Guard guard, TimeProvider clock)
{
    /// <summary>The extension of an assessment package file.</summary>
    public const string AssessmentExtension = ".adastra-exam";

    public async Task<PackageExportResult> ExportAssessmentAsync(Actor? actor, long assessmentId, long sectionId, string passphrase)
    {
        await guard.RequireAsync(actor, Permission.ManageAssessments, "ExportAssessmentPackage");
        if (!PackageFile.PassphraseLongEnough(passphrase)) return PackageExportResult.Refused(PackageExportError.PassphraseTooShort);

        using var db = factory.Create();
        var assessment = await db.Assessments.AsNoTracking().SingleOrDefaultAsync(a => a.Id == assessmentId && a.OwnerUserId == actor!.UserId);
        if (assessment is null) return PackageExportResult.Refused(PackageExportError.NotFound);

        var given = await (from w in db.AssessmentSections.AsNoTracking()
                           where w.AssessmentId == assessmentId && w.SectionId == sectionId
                           join s in db.Sections on w.SectionId equals s.Id
                           join sub in db.Subjects on s.SubjectId equals sub.Id
                           select new { w.OpensUtc, w.ClosesUtc, w.TimeLimitMinutes, sub.Code, s.Name }).SingleOrDefaultAsync();
        if (given is null) return PackageExportResult.Refused(PackageExportError.NotFound);
        if (assessment.Status != AssessmentStatus.Published) return PackageExportResult.Refused(PackageExportError.NotPublished);

        var rows = await db.AssessmentQuestions.AsNoTracking().Where(r => r.AssessmentId == assessmentId).OrderBy(r => r.Position).ToListAsync();
        var rowIds = rows.Select(r => r.Id).ToList();
        var tests = (await db.AssessmentTestCases.AsNoTracking().Where(t => rowIds.Contains(t.AssessmentQuestionId)).ToListAsync())
            .ToLookup(t => t.AssessmentQuestionId);

        var now = clock.GetUtcNow().UtcDateTime;
        var className = $"{given.Code} {given.Name}";
        var content = new AssessmentPackage(
            Guid.NewGuid(), now, assessment.Id, sectionId, className, assessment.Title, assessment.Instructions, assessment.Mode,
            AsUtc(given.OpensUtc), AsUtc(given.ClosesUtc), given.TimeLimitMinutes, assessment.MaxSubmissions, assessment.MaxRunsPerQuestion,
            rows.Select(r => StudentProjection.Question(r, tests[r.Id])).ToList());
        var file = PackageFile.SealAssessment(content, passphrase);

        db.AuditEvents.Add(new AuditEvent
        {
            OccurredUtc = now,
            ActorUserId = actor!.UserId,
            Action = "PackageExported",
            TargetType = "Assessment",
            TargetId = assessment.Id.ToString(CultureInfo.InvariantCulture),
            Outcome = AuditOutcome.Succeeded,
            Details = $"{assessment.Title} for {className} (package {content.PackageId})",
        });
        await db.SaveChangesAsync();

        return new PackageExportResult(null, file, content.PackageId, SafeFileName($"{assessment.Title} - {className}") + AssessmentExtension);
    }

    private static DateTime? AsUtc(DateTime? value) => value is { } v ? DateTime.SpecifyKind(v, DateTimeKind.Utc) : null;

    /// <summary>Characters Windows refuses in a file name become "-"; trailing dots and spaces go (Windows drops them).</summary>
    private static string SafeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var safe = new string(name.Select(c => Array.IndexOf(invalid, c) >= 0 ? '-' : c).ToArray()).TrimEnd('.', ' ');
        return safe.Length == 0 ? "assessment" : safe;
    }
}
