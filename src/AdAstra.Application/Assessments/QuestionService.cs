using System.Globalization;
using AdAstra.Application.Accounts;
using AdAstra.Application.Data;
using AdAstra.Application.Execution;
using AdAstra.Domain;
using Microsoft.EntityFrameworkCore;

namespace AdAstra.Application.Assessments;

/// <summary>
/// F-TCH-03 / F-TCH-04 (P05-02): the teacher's question bank. Writes need <see cref="Permission.ManageQuestions"/>,
/// reads need <see cref="Permission.ViewQuestionBank"/>; each is checked first, so a refusal by role is audited.
/// Rules held here (DATABASE.md §2.2):
/// <list type="bullet">
/// <item>only the owner edits or deletes a question; a foreign one answers <see cref="QuestionError.NotFound"/>, as does a missing one;</item>
/// <item>another teacher reads and clones a question only when it is shared; reading it never shows them its reference solution,
/// but a clone copies the solution and every test, hidden ones included, into their own private question (owner decision s66 #3:
/// teachers are trusted with each other's shared questions; confirmed again at the s86 security review);</item>
/// <item>a bad field refuses the whole save with one message per field; nothing is written;</item>
/// <item>changing the language or the reference solution clears "ready" (the solution must be checked again);</item>
/// <item>a question an assessment uses is not deleted; its tests go with it otherwise.</item>
/// </list>
/// Audit rows carry the title only, never the statement, tests or solution (hidden tests stay out of logs).
/// </summary>
public sealed class QuestionService(IAppDbContextFactory factory, Guard guard, TimeProvider clock)
{
    // ---- reading ---------------------------------------------------------------------------------------------

    /// <summary>The question for the editor, or null when it doesn't exist or is another teacher's private one.</summary>
    public async Task<QuestionView?> GetAsync(Actor? actor, long id)
    {
        await guard.RequireAsync(actor, Permission.ViewQuestionBank, "ViewQuestion");

        using var db = factory.Create();
        var q = await db.Questions.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id);
        if (q is null || !CanRead(q, actor!)) return null;

        var owner = await db.Users.Where(u => u.Id == q.OwnerUserId).Select(u => u.DisplayName).SingleAsync();
        var tests = await db.TestCases.CountAsync(t => t.QuestionId == id);
        var mine = q.OwnerUserId == actor!.UserId;
        return new QuestionView(q.Id, q.OwnerUserId, owner, mine, q.Title, q.Statement, q.StarterCode, q.Language, q.Difficulty,
            SplitTags(q.Tags), q.IsShared, Enum.Parse<ScoringMode>(q.ScoringMode), mine ? q.ReferenceSolution : "", q.IsReady, tests,
            q.CreatedUtc, q.UpdatedUtc);
    }

    /// <summary>The bank list, narrowed by the filter, the most recently edited first.</summary>
    public async Task<IReadOnlyList<QuestionSummary>> ListAsync(Actor? actor, QuestionFilter filter)
    {
        await guard.RequireAsync(actor, Permission.ViewQuestionBank, "ListQuestions");

        var me = actor!.UserId;
        using var db = factory.Create();
        var query = db.Questions.AsNoTracking().AsQueryable();
        query = filter.Scope switch
        {
            QuestionScope.Mine => query.Where(q => q.OwnerUserId == me),
            QuestionScope.Shared => query.Where(q => q.IsShared && q.OwnerUserId != me),
            _ => query.Where(q => q.OwnerUserId == me || q.IsShared),
        };
        if (!string.IsNullOrWhiteSpace(filter.Language)) query = query.Where(q => q.Language == filter.Language);
        if (filter.Difficulty is { } difficulty) query = query.Where(q => q.Difficulty == difficulty);
        if (!string.IsNullOrWhiteSpace(filter.Text))
        {
            var text = filter.Text.Trim();
            query = query.Where(q => EF.Functions.Like(q.Title, "%" + text + "%"));
        }

        var rows = await query.ToListAsync();
        if (!string.IsNullOrWhiteSpace(filter.Tag))
        {
            var tag = filter.Tag.Trim();
            rows = rows.Where(q => SplitTags(q.Tags).Contains(tag, StringComparer.OrdinalIgnoreCase)).ToList();
        }
        if (rows.Count == 0) return [];

        var ids = rows.Select(q => q.Id).ToList();
        var owners = rows.Select(q => q.OwnerUserId).Distinct().ToList();
        var names = await db.Users.Where(u => owners.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName);
        var counts = await db.TestCases.Where(t => ids.Contains(t.QuestionId))
            .GroupBy(t => t.QuestionId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count);

        return rows
            .OrderByDescending(q => q.UpdatedUtc).ThenByDescending(q => q.Id)
            .Select(q => new QuestionSummary(q.Id, q.Title, q.Language, q.Difficulty, SplitTags(q.Tags), q.IsShared,
                q.OwnerUserId == me, names[q.OwnerUserId], q.IsReady, counts.GetValueOrDefault(q.Id), q.UpdatedUtc))
            .ToList();
    }

    // ---- writing ---------------------------------------------------------------------------------------------

    public async Task<QuestionResult> CreateAsync(Actor? actor, QuestionInput input)
    {
        await guard.RequireAsync(actor, Permission.ManageQuestions, "CreateQuestion");

        var problems = Validate(input);
        if (problems.Count > 0) return QuestionResult.Invalid(problems);

        var now = clock.GetUtcNow().UtcDateTime;
        var question = new Question { OwnerUserId = actor!.UserId, Title = input.Title.Trim(), Language = input.Language, CreatedUtc = now, UpdatedUtc = now };
        Apply(question, input);

        using var db = factory.Create();
        using var transaction = await db.Database.BeginTransactionAsync();
        db.Questions.Add(question);
        await db.SaveChangesAsync();
        db.AuditEvents.Add(Audit(actor, "QuestionCreated", question.Id, question.Title));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return QuestionResult.Ok(question.Id);
    }

    public async Task<QuestionResult> UpdateAsync(Actor? actor, long id, QuestionInput input)
    {
        await guard.RequireAsync(actor, Permission.ManageQuestions, "UpdateQuestion");

        using var db = factory.Create();
        var question = await db.Questions.SingleOrDefaultAsync(q => q.Id == id && q.OwnerUserId == actor!.UserId);
        if (question is null) return QuestionResult.Refused(QuestionError.NotFound);

        var problems = Validate(input);
        if (problems.Count > 0) return QuestionResult.Invalid(problems);

        // The reference solution was checked against the old language and code: a change means it must be checked again.
        if (question.Language != input.Language || question.ReferenceSolution != input.ReferenceSolution) question.IsReady = false;
        Apply(question, input);
        question.UpdatedUtc = clock.GetUtcNow().UtcDateTime;

        using var transaction = await db.Database.BeginTransactionAsync();
        db.AuditEvents.Add(Audit(actor!, "QuestionUpdated", question.Id, question.Title));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return QuestionResult.Ok(question.Id);
    }

    /// <summary>A private copy (title + " (copy)") with its reference solution and all its tests, hidden ones included, owned by the
    /// actor (s66 #3). Needs the question to be theirs or shared.</summary>
    public async Task<QuestionResult> CloneAsync(Actor? actor, long id)
    {
        await guard.RequireAsync(actor, Permission.ManageQuestions, "CloneQuestion");

        using var db = factory.Create();
        var source = await db.Questions.AsNoTracking().SingleOrDefaultAsync(q => q.Id == id);
        if (source is null || !CanRead(source, actor!)) return QuestionResult.Refused(QuestionError.NotFound);

        var now = clock.GetUtcNow().UtcDateTime;
        var title = source.Title + " (copy)";
        if (title.Length > QuestionRules.MaxTitleLength) title = source.Title[..(QuestionRules.MaxTitleLength - " (copy)".Length)] + " (copy)";
        var copy = new Question
        {
            OwnerUserId = actor!.UserId, Title = title, Statement = source.Statement, StarterCode = source.StarterCode,
            Language = source.Language, Difficulty = source.Difficulty, Tags = source.Tags, IsShared = false,
            ScoringMode = source.ScoringMode, ReferenceSolution = source.ReferenceSolution, IsReady = source.IsReady,
            CreatedUtc = now, UpdatedUtc = now,
        };
        var tests = await db.TestCases.AsNoTracking().Where(t => t.QuestionId == id).OrderBy(t => t.Position).ToListAsync();

        using var transaction = await db.Database.BeginTransactionAsync();
        db.Questions.Add(copy);
        await db.SaveChangesAsync();
        foreach (var t in tests)
        {
            db.TestCases.Add(new TestCase
            {
                QuestionId = copy.Id, Position = t.Position, Input = t.Input, ExpectedOutput = t.ExpectedOutput, IsHidden = t.IsHidden,
                ComparisonKind = t.ComparisonKind, AbsoluteTolerance = t.AbsoluteTolerance, RelativeTolerance = t.RelativeTolerance, Weight = t.Weight,
            });
        }
        db.AuditEvents.Add(Audit(actor, "QuestionCloned", copy.Id, copy.Title));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return QuestionResult.Ok(copy.Id);
    }

    public async Task<QuestionResult> DeleteAsync(Actor? actor, long id)
    {
        await guard.RequireAsync(actor, Permission.ManageQuestions, "DeleteQuestion");

        using var db = factory.Create();
        var question = await db.Questions.SingleOrDefaultAsync(q => q.Id == id && q.OwnerUserId == actor!.UserId);
        if (question is null) return QuestionResult.Refused(QuestionError.NotFound);
        if (await db.AssessmentQuestions.AnyAsync(a => a.QuestionId == id)) return QuestionResult.Refused(QuestionError.InUse);

        using var transaction = await db.Database.BeginTransactionAsync();
        db.Questions.Remove(question);   // its tests go with it (CASCADE)
        db.AuditEvents.Add(Audit(actor!, "QuestionDeleted", id, question.Title));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return QuestionResult.Ok(id);
    }

    // ---- rules -----------------------------------------------------------------------------------------------

    private static bool CanRead(Question q, Actor actor) => q.OwnerUserId == actor.UserId || q.IsShared;

    private static List<QuestionProblem> Validate(QuestionInput input)
    {
        var problems = new List<QuestionProblem>();
        var title = input.Title?.Trim() ?? "";
        if (title.Length == 0) problems.Add(new(QuestionField.Title, "Give the question a title."));
        else if (title.Length > QuestionRules.MaxTitleLength) problems.Add(new(QuestionField.Title, $"The title can be at most {QuestionRules.MaxTitleLength} characters."));

        if (!QuestionRules.Languages.Contains(input.Language ?? "")) problems.Add(new(QuestionField.Language, "Choose C, C++, Java, Python or C#."));

        if ((input.Statement?.Length ?? 0) > QuestionRules.MaxStatementLength)
            problems.Add(new(QuestionField.Statement, $"The statement can be at most {QuestionRules.MaxStatementLength.ToString("N0", CultureInfo.InvariantCulture)} characters."));
        if ((input.StarterCode?.Length ?? 0) > QuestionRules.MaxCodeLength)
            problems.Add(new(QuestionField.StarterCode, $"The starter code can be at most {QuestionRules.MaxCodeLength.ToString("N0", CultureInfo.InvariantCulture)} characters."));
        if ((input.ReferenceSolution?.Length ?? 0) > QuestionRules.MaxCodeLength)
            problems.Add(new(QuestionField.ReferenceSolution, $"The reference solution can be at most {QuestionRules.MaxCodeLength.ToString("N0", CultureInfo.InvariantCulture)} characters."));
        if (string.Join(",", SplitTags(input.Tags)).Length > QuestionRules.MaxTagsLength)
            problems.Add(new(QuestionField.Tags, $"The tags can be at most {QuestionRules.MaxTagsLength} characters together."));
        return problems;
    }

    /// <summary>Copies the editable fields onto the row. Title and tags are tidied here; the caller validated first.</summary>
    private static void Apply(Question q, QuestionInput input)
    {
        q.Title = input.Title.Trim();
        q.Statement = input.Statement ?? "";
        q.StarterCode = input.StarterCode ?? "";
        q.Language = input.Language;
        q.Difficulty = input.Difficulty;
        q.Tags = string.Join(",", SplitTags(input.Tags));
        q.IsShared = input.IsShared;
        q.ScoringMode = input.ScoringMode.ToString();
        q.ReferenceSolution = input.ReferenceSolution ?? "";
    }

    /// <summary>"Loops,, input ,loops" → ["Loops", "input"]: trimmed, empty dropped, repeats (any letter case) dropped.</summary>
    private static List<string> SplitTags(string? tags) => (tags ?? "")
        .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToList();

    private AuditEvent Audit(Actor actor, string action, long id, string title) => new()
    {
        OccurredUtc = clock.GetUtcNow().UtcDateTime,
        ActorUserId = actor.UserId,
        Action = action,
        TargetType = "Question",
        TargetId = id.ToString(CultureInfo.InvariantCulture),
        Outcome = AuditOutcome.Succeeded,
        Details = title,
    };
}
