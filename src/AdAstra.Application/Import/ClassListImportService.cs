using System.Globalization;
using AdAstra.Application.Accounts;
using AdAstra.Application.Data;
using AdAstra.Domain;
using Microsoft.EntityFrameworkCore;

namespace AdAstra.Application.Import;

/// <summary>
/// F-ADM-03 (P04-F02): import a class list into a section (rules: DATABASE.md §3.4 item 4, "Decided s54").
/// Needs <see cref="Permission.ManageAccounts"/> (it makes accounts) and <see cref="Permission.ManageAcademicStructure"/> (it enrols).
/// <see cref="PreviewAsync"/> saves nothing. <see cref="ConfirmAsync"/> reads the database again inside one transaction (the
/// preview may be minutes old), skips error rows, makes missing students with an app-made password the person must change,
/// enrols new and existing students, and writes ONE audit row. Passwords go back to the caller once and nowhere else.
/// </summary>
public sealed class ClassListImportService(IAppDbContextFactory factory, Guard guard, IPasswordHasher hasher, TimeProvider clock)
{
    public async Task<ImportPreviewResult> PreviewAsync(Actor? actor, long sectionId, IReadOnlyList<ClassListRow> rows)
    {
        await RequireBothAsync(actor, "PreviewImport");

        using var db = factory.Create();
        var refusal = await CheckSectionAsync(db, sectionId);
        if (refusal is not null) return new ImportPreviewResult(refusal, null);
        if (rows.Count == 0) return new ImportPreviewResult(ImportError.NothingToImport, null);

        return new ImportPreviewResult(null, new ImportPreview(sectionId, await EvaluateAsync(db, sectionId, rows)));
    }

    public async Task<ImportResult> ConfirmAsync(Actor? actor, long sectionId, IReadOnlyList<ClassListRow> rows)
    {
        await RequireBothAsync(actor, "ImportClassList");

        using var db = factory.Create();
        var refusal = await CheckSectionAsync(db, sectionId);
        if (refusal is not null) return ImportResult.Refused(refusal.Value);

        using var transaction = await db.Database.BeginTransactionAsync();
        var evaluated = await EvaluateAsync(db, sectionId, rows);   // again, inside the transaction
        var skipped = evaluated.Where(r => r.Outcome == ImportRowOutcome.Error).ToList();
        var work = evaluated.Where(r => r.Outcome is ImportRowOutcome.CreateAndEnrol or ImportRowOutcome.EnrolExisting).ToList();
        if (work.Count == 0) return ImportResult.Refused(ImportError.NothingToImport);

        var now = clock.GetUtcNow().UtcDateTime;
        var minimum = await AuthenticationService.MinimumLengthAsync(db);
        var issued = new List<IssuedAccount>();
        var toEnrol = new List<long>();

        var existingByName = await ExistingStudentsAsync(db, work.Select(w => w.Row.StudentNumber));
        foreach (var item in work)
        {
            if (item.Outcome == ImportRowOutcome.EnrolExisting)
            {
                toEnrol.Add(existingByName[item.Row.StudentNumber.ToUpperInvariant()]);
                continue;
            }

            var password = TemporaryPassword.Generate(minimum);
            var user = new User
            {
                Username = item.Row.StudentNumber,
                DisplayName = item.Row.DisplayName,
                PasswordHash = hasher.Hash(password),
                MustChangePassword = true,
                CreatedUtc = now,
            };
            user.Roles.Add(new UserRole { Role = Role.Student });
            db.Users.Add(user);
            await db.SaveChangesAsync();
            toEnrol.Add(user.Id);
            issued.Add(new IssuedAccount(user.Username, user.DisplayName, password));
        }

        foreach (var userId in toEnrol) db.Enrolments.Add(new Enrolment { SectionId = sectionId, StudentUserId = userId, EnrolledUtc = now });
        db.AuditEvents.Add(new AuditEvent
        {
            OccurredUtc = now,
            ActorUserId = actor!.UserId,
            Action = "Imported",
            TargetType = "Section",
            TargetId = sectionId.ToString(CultureInfo.InvariantCulture),
            Outcome = AuditOutcome.Succeeded,
            Details = $"{issued.Count} created, {toEnrol.Count} enrolled, {skipped.Count} skipped",
        });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return new ImportResult(null, issued, issued.Count, toEnrol.Count, skipped);
    }

    // ---- helpers ---------------------------------------------------------------------------------------------------

    private async Task RequireBothAsync(Actor? actor, string action)
    {
        await guard.RequireAsync(actor, Permission.ManageAccounts, action);
        await guard.RequireAsync(actor, Permission.ManageAcademicStructure, action);
    }

    private static async Task<ImportError?> CheckSectionAsync(IAppDbContext db, long sectionId)
    {
        var section = await db.Sections.SingleOrDefaultAsync(s => s.Id == sectionId);
        if (section is null) return ImportError.SectionNotFound;
        var status = await db.Terms.Where(t => t.Id == section.TermId).Select(t => t.Status).SingleAsync();
        return status == TermStatus.Archived ? ImportError.TermArchived : null;
    }

    /// <summary>Active student accounts among these numbers, keyed by the number in upper case (SQLite NOCASE folds ASCII only, as does a username).</summary>
    private static async Task<Dictionary<string, long>> ExistingStudentsAsync(IAppDbContext db, IEnumerable<string> numbers)
    {
        var wanted = numbers.ToList();
        var found = await db.Users
            .Where(u => wanted.Contains(u.Username) && u.Status == UserStatus.Active && u.Roles.Any(r => r.Role == Role.Student))
            .Select(u => new { u.Id, u.Username })
            .ToListAsync();
        return found.ToDictionary(u => u.Username.ToUpperInvariant(), u => u.Id);
    }

    private static async Task<IReadOnlyList<ImportRowPreview>> EvaluateAsync(IAppDbContext db, long sectionId, IReadOnlyList<ClassListRow> rows)
    {
        var numbers = rows.Select(r => r.StudentNumber.Trim()).Where(UsernameRule.IsValid).ToList();
        var accounts = (await db.Users
                .Where(u => numbers.Contains(u.Username))
                .Select(u => new { u.Id, u.Username, u.Status, IsStudent = u.Roles.Any(r => r.Role == Role.Student) })
                .ToListAsync())
            .ToDictionary(u => u.Username.ToUpperInvariant());
        var enrolled = (await db.Enrolments.Where(e => e.SectionId == sectionId).Select(e => e.StudentUserId).ToListAsync()).ToHashSet();

        var seen = new HashSet<string>();
        var result = new List<ImportRowPreview>();
        foreach (var source in rows)
        {
            var row = source with { StudentNumber = source.StudentNumber.Trim(), DisplayName = source.DisplayName.Trim() };
            ImportRowPreview Bad(ImportRowError error) => new(row, ImportRowOutcome.Error, error);

            if (row.StudentNumber.Length == 0) { result.Add(Bad(ImportRowError.MissingNumber)); continue; }
            if (!UsernameRule.IsValid(row.StudentNumber)) { result.Add(Bad(ImportRowError.InvalidUsername)); continue; }
            if (!seen.Add(row.StudentNumber.ToUpperInvariant())) { result.Add(Bad(ImportRowError.DuplicateInFile)); continue; }

            if (!accounts.TryGetValue(row.StudentNumber.ToUpperInvariant(), out var account))
            {
                result.Add(row.DisplayName.Length == 0 ? Bad(ImportRowError.MissingName) : new(row, ImportRowOutcome.CreateAndEnrol, null));
                continue;
            }
            if (account.Status == UserStatus.Deactivated) { result.Add(Bad(ImportRowError.ExistingDeactivated)); continue; }
            if (!account.IsStudent) { result.Add(Bad(ImportRowError.ExistingNotAStudent)); continue; }
            result.Add(new(row, enrolled.Contains(account.Id) ? ImportRowOutcome.AlreadyEnrolled : ImportRowOutcome.EnrolExisting, null));
        }
        return result;
    }
}
