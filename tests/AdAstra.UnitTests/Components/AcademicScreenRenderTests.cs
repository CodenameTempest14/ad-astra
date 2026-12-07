using AdAstra.Application.Academic;
using AdAstra.Application.Accounts;
using AdAstra.Domain;
using AdAstra.UI.Components.Academic;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using Xunit;

namespace AdAstra.UnitTests.Components;

/// <summary>
/// P04-UI-05: what a screenshot compare cannot see about the academic screen. Each test fails if a component stops saying the
/// thing: a status shown as a word, an archived term's people lists drawn without change buttons, an empty list saying what to do,
/// a refusal shown inside its dialog, closed dialogs drawing nothing. Made-up names only.
/// </summary>
[Trait("Category", "Fast")]
public sealed class AcademicScreenRenderTests
{
    private sealed class NoJs : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => default;
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => default;
    }

    private static string Render<T>(Dictionary<string, object?> parameters) where T : IComponent
    {
        using var services = new ServiceCollection().AddLogging().AddSingleton<IJSRuntime>(new NoJs()).AddSingleton(TimeProvider.System).BuildServiceProvider();
        using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        return renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<T>(ParameterView.FromDictionary(parameters))).ToHtmlString()).GetAwaiter().GetResult();
    }

    private static readonly PersonView Teacher = new(11, "teacher.one", "Sample Teacher One", UserStatus.Active);
    private static readonly PersonView GoneTeacher = new(12, "teacher.two", "Sample Teacher Two", UserStatus.Deactivated);

    private static SectionView Section(TermStatus status = TermStatus.Active, params PersonView[] teachers) =>
        new(1, 21, "1st Semester", "2026-2027", status, 1, "CS101", "Introduction to Programming", "BSCS 1-A", teachers, 5);

    // ---- terms ------------------------------------------------------------------------------------

    [Fact]
    public void A_term_says_Active_or_Archived_in_words_with_its_dates_and_one_Edit_each()
    {
        var years = new List<SchoolYearView>
        {
            new(2, "2026-2027", new(2026, 8, 1), new(2027, 5, 31), [new(21, 2, "1st Semester", new(2026, 8, 1), new(2026, 12, 20), TermStatus.Active, 3)]),
            new(1, "2025-2026", new(2025, 8, 1), new(2026, 5, 31), [new(11, 1, "1st Semester", new(2025, 8, 1), new(2025, 12, 20), TermStatus.Archived, 1)]),
        };

        var html = Render<TermsPanel>(new() { ["Years"] = years });

        Assert.Contains("badge bg-primary-lt\">Active", html);
        Assert.Contains("badge bg-secondary-lt\">Archived", html);
        Assert.Contains("1 Aug 2026", html);   // the range is "1 Aug 2026 – 20 Dec 2026" (the dash is an HTML entity in the renderer output)
        Assert.Contains("20 Dec 2026", html);
        Assert.Equal(2, html.Split("data-action=\"edit-term\"").Length - 1);   // one Edit per term (the menu items only exist while a menu is open)
    }

    [Fact]
    public void A_school_year_without_terms_says_so_and_no_years_say_what_to_do()
    {
        var empty = new SchoolYearView(1, "2026-2027", new(2026, 8, 1), new(2027, 5, 31), []);
        Assert.Contains("No terms in this school year yet.", Render<TermsPanel>(new() { ["Years"] = new List<SchoolYearView> { empty } }));

        var none = Render<TermsPanel>(new() { ["Years"] = new List<SchoolYearView>() });
        Assert.Contains("No school years yet", none);
        Assert.Contains("Choose New school year", none);
    }

    // ---- sections and subjects ----------------------------------------------------------------------

    [Fact]
    public void A_section_row_shows_teachers_by_name_or_No_teacher_yet_and_marks_an_archived_term()
    {
        var html = Render<SectionsPanel>(new()
        {
            ["Sections"] = new List<SectionView> { Section(TermStatus.Active, Teacher), Section(TermStatus.Archived) },
        });

        Assert.Contains("Sample Teacher One", html);
        Assert.Contains("No teacher yet", html);
        Assert.Equal(1, html.Split("badge bg-secondary-lt\">Archived").Length - 1);
        Assert.Contains("data-action=\"people\"", html);
    }

    [Fact]
    public void Empty_subject_and_section_lists_say_what_to_do_next()
    {
        Assert.Contains("No subjects yet", Render<SubjectsPanel>(new() { ["Subjects"] = new List<SubjectView>() }));
        Assert.Contains("Choose New subject", Render<SubjectsPanel>(new() { ["Subjects"] = new List<SubjectView>() }));
        var sections = Render<SectionsPanel>(new() { ["Sections"] = new List<SectionView>() });
        Assert.Contains("No sections yet", sections);
        Assert.Contains("needs a term and a subject", sections);
    }

    // ---- dialogs --------------------------------------------------------------------------------------

    [Fact]
    public void The_people_dialog_of_an_archived_term_draws_the_lists_but_no_change_buttons()
    {
        var html = Render<AcademicPeopleDialog>(new()
        {
            ["Open"] = true,
            ["Section"] = Section(TermStatus.Archived, Teacher, GoneTeacher),
            ["ReadOnly"] = true,
            ["Roster"] = new List<PersonView> { new(31, "student.f", "Sample Student F", UserStatus.Active) },
        });

        Assert.Contains("This term is archived", html);
        Assert.Contains("Sample Teacher One", html);
        Assert.Contains("Sample Student F", html);
        Assert.Contains("Deactivated", html);
        Assert.DoesNotContain("people-assign", html);
        Assert.DoesNotContain("people-enrol", html);
        Assert.DoesNotContain("remove-teacher", html);
        Assert.DoesNotContain("unenrol", html);
    }

    [Fact]
    public void The_people_dialog_of_an_active_term_offers_assign_enrol_and_one_remove_per_person()
    {
        var html = Render<AcademicPeopleDialog>(new()
        {
            ["Open"] = true,
            ["Section"] = Section(TermStatus.Active, Teacher),
            ["Roster"] = new List<PersonView> { new(31, "student.f", "Sample Student F", UserStatus.Active), new(32, "student.g", "Sample Student G", UserStatus.Active) },
            ["TeacherChoices"] = new List<AccountSummary> { new(13, "teacher.three", "Sample Teacher Three", new HashSet<Role> { Role.Teacher }, UserStatus.Active, false, false, null) },
            ["Error"] = AcademicStructureViewModel.Describe(AcademicError.NotAnActiveStudent),
        });

        Assert.Contains("people-assign", html);
        Assert.Contains("people-enrol", html);
        Assert.Contains("Sample Teacher Three (teacher.three)", html);
        Assert.Equal(1, html.Split("data-action=\"remove-teacher\"").Length - 1);
        Assert.Equal(2, html.Split("data-action=\"unenrol\"").Length - 1);
        Assert.Contains("Students <span class=\"text-secondary fw-normal\">(2)</span>", html);
        Assert.Contains("Only an active student can be enrolled", html);
    }

    [Fact]
    public void The_form_dialog_asks_only_for_the_fields_of_its_kind_and_shows_a_refusal_inside()
    {
        string Form(AcademicDialog kind, bool edit = false, string? error = null) => Render<AcademicFormDialog>(new() { ["Open"] = true, ["Kind"] = kind, ["IsEdit"] = edit, ["Error"] = error });

        var year = Form(AcademicDialog.SchoolYear, error: "The end date must be after the start date.");
        Assert.Contains("academic-starts", year);
        Assert.DoesNotContain("academic-code", year);
        Assert.DoesNotContain("academic-term", year);
        Assert.Contains("academic-form-error", year);
        Assert.Contains("The end date must be after the start date.", year);

        var term = Form(AcademicDialog.Term);
        Assert.Contains("academic-year", term);
        Assert.Contains("academic-ends", term);

        var subject = Form(AcademicDialog.Subject);
        Assert.Contains("academic-code", subject);
        Assert.DoesNotContain("academic-starts", subject);

        var section = Form(AcademicDialog.Section);
        Assert.Contains("academic-term", section);
        Assert.Contains("academic-subject", section);

        var rename = Form(AcademicDialog.Section, edit: true);
        Assert.DoesNotContain("academic-term", rename);   // renaming only asks the name
        Assert.Contains("Rename section", rename);
        Assert.Contains("Save changes", rename);
    }

    [Fact]
    public void The_delete_dialog_names_the_item_and_shows_a_refusal_and_closed_dialogs_draw_nothing()
    {
        var open = Render<AcademicDeleteDialog>(new()
        {
            ["Open"] = true, ["Kind"] = "Term", ["ItemName"] = "1st Semester", ["Detail"] = "Only a term with no sections can be deleted.",
            ["Error"] = AcademicStructureViewModel.Describe(AcademicError.NotEmpty, AcademicItem.Term),
        });
        Assert.Contains("Delete term?", open);
        Assert.Contains("1st Semester", open);
        Assert.Contains("still has sections", open);

        Assert.DoesNotContain("modal", Render<AcademicDeleteDialog>(new() { ["Open"] = false, ["Kind"] = "Term", ["ItemName"] = "x" }));
        Assert.DoesNotContain("modal", Render<AcademicFormDialog>(new() { ["Open"] = false, ["Kind"] = AcademicDialog.Subject }));
        Assert.DoesNotContain("modal", Render<AcademicPeopleDialog>(new() { ["Open"] = false }));
    }

    [Fact]
    public void The_tabs_show_their_counts_and_mark_the_open_one()
    {
        var html = Render<AcademicTabs>(new() { ["Current"] = AcademicTab.Subjects, ["TermCount"] = 4, ["SubjectCount"] = 2, ["SectionCount"] = 7 });

        Assert.Contains("data-tab=\"subjects\" aria-selected=\"true\"", html);
        Assert.Contains("data-tab=\"terms\" aria-selected=\"false\"", html);
        Assert.Contains("badge bg-secondary-lt ms-2\">7", html);
        Assert.Equal(1, html.Split("nav-link active").Length - 1);
    }
}
