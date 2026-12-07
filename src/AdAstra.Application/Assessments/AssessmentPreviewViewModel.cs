using AdAstra.Application.Accounts;

namespace AdAstra.Application.Assessments;

/// <summary>
/// P05-UI-06: the state of the assessment preview (<c>/assessments/{id}/preview</c>), kept out of the Razor file so it is tested
/// without a browser. Everything on screen comes from <see cref="AssessmentService.PreviewAsync"/>, which decides what a student
/// may see (hidden tests only as a count, no reference solution: one filter, P05-05). This class only walks its questions one at a
/// time and says "not found" or "not allowed" like the editor. The preview reads what is SAVED; it changes nothing. One instance
/// per visit (registered transient).
/// </summary>
public sealed class AssessmentPreviewViewModel(AssessmentService service, ICurrentSession session)
{
    public const string NotAllowedMessage = "You are not allowed to preview assessments.";

    public long Id { get; private set; }

    /// <summary>True once <see cref="LoadAsync"/> has run (the page shows a spinner before).</summary>
    public bool Loaded { get; private set; }

    /// <summary>The service refused (a student, or nobody signed in): the page shows a notice instead of the preview.</summary>
    public bool AccessDenied { get; private set; }

    /// <summary>No such assessment, or another teacher's (the service gives the same answer for both).</summary>
    public bool NotFound { get; private set; }

    /// <summary>Why the preview isn't shown, when it was refused. Null = none.</summary>
    public string? Message { get; private set; }

    /// <summary>The assessment as a student would see it; null when not found or refused.</summary>
    public AssessmentPreview? Preview { get; private set; }

    /// <summary>The question on screen, from 0.</summary>
    public int Index { get; private set; }

    public int Count => Preview?.Questions.Count ?? 0;
    public bool HasQuestions => Count > 0;
    public PreviewQuestion? Current => HasQuestions ? Preview!.Questions[Index] : null;
    public bool CanGoPrevious => Index > 0;
    public bool CanGoNext => Index < Count - 1;

    /// <summary>"Question 2 of 3"; empty when there are no questions.</summary>
    public string QuestionLabel => HasQuestions ? AssessmentPreviewText.QuestionOf(Index + 1, Count) : "";

    public void Next()
    {
        if (CanGoNext) Index++;
    }

    public void Previous()
    {
        if (CanGoPrevious) Index--;
    }

    public async Task LoadAsync(long id)
    {
        Id = id;
        Index = 0;
        Preview = null;
        AccessDenied = NotFound = false;
        Message = null;
        try
        {
            Preview = await service.PreviewAsync(session.Actor, id);
            NotFound = Preview is null;
        }
        catch (NotAuthorizedException)
        {
            AccessDenied = true;
            Message = NotAllowedMessage;
        }
        Loaded = true;
    }
}
