using System.Globalization;
using System.Text;
using AdAstra.Application.Accounts;
using AdAstra.Application.Import;
using AdAstra.Domain;
using AdAstra.Infrastructure.Import;
using AdAstra.Infrastructure.Security;
using AdAstra.IntegrationTests.Academic;
using Xunit;

namespace AdAstra.IntegrationTests.Import;

/// <summary>
/// P04-UI-06 (F-ADM-03): the state and rules of the class-list import wizard (template admin-class-import), tested without a browser
/// against the REAL import service, the REAL file reader and a real SQLite file. The service's own rules have their own tests; here we
/// test what the screen adds: the three steps, which sections can be chosen, the file problems, plain-word refusals, and that the
/// one-time passwords are forgotten when the person leaves the last step. Placeholder names only.
/// </summary>
[Trait("Category", "Integration")]
public sealed class ClassImportViewModelTests : IDisposable
{
    private readonly AcademicTestBed _bed = new();
    private readonly CurrentSession _session = new();

    public void Dispose() => _bed.Dispose();

    private ClassImportViewModel NewViewModel() => new(
        new ClassListImportService(_bed.Factory, new Guard(_bed.Factory, _bed.Clock), new Pbkdf2PasswordHasher(iterations: 1000), _bed.Clock),
        new ClassListFileReader(),
        _bed.Service,
        _session);

    private Actor SignInAsAdministrator()
    {
        var actor = _bed.Admin();
        _session.SignIn(new SignedInUser(actor.UserId, "admin", "Sample admin", actor.Roles, false));
        return actor;
    }

    private async Task<(ClassImportViewModel Vm, long Section, Actor Admin)> ReadyAsync()
    {
        var admin = SignInAsAdministrator();
        var ids = await _bed.BuildBasicAsync(admin);
        var vm = NewViewModel();
        await vm.LoadAsync();
        return (vm, ids.Section, admin);
    }

    private static string Id(long id) => id.ToString(CultureInfo.InvariantCulture);

    private static MemoryStream Csv(string text) => new(Encoding.UTF8.GetBytes(text));

    private const string GoodList = "Student number,Name\n2026001,Sample One\n2026002,Sample Two\n";

    // ---- opening the screen -----------------------------------------------------------------------------------------

    [Fact]
    public async Task An_administrator_starts_on_the_first_step_with_the_sections_of_active_terms_to_choose_from()
    {
        var admin = SignInAsAdministrator();
        var ids = await _bed.BuildBasicAsync(admin);
        var oldTerm = await _bed.Service.CreateTermAsync(admin, ids.Year, "Summer", AcademicTestBed.D(2027, 4, 1), AcademicTestBed.D(2027, 5, 30));
        var oldSection = await _bed.Service.CreateSectionAsync(admin, oldTerm.Id!.Value, ids.Subject, "BSCS 1-S");
        Assert.True((await _bed.Service.SetTermStatusAsync(admin, oldTerm.Id!.Value, TermStatus.Archived)).Succeeded);

        var vm = NewViewModel();
        await vm.LoadAsync();

        Assert.False(vm.AccessDenied);
        Assert.Equal(ImportStep.Choose, vm.Step);
        var choice = Assert.Single(vm.SectionChoices);   // the archived term's section is read-only, so it is not offered
        Assert.Equal(Id(ids.Section), choice.Value);
        Assert.Equal("CS101 · BSCS 1-A (2026-2027 · 1st Semester)", choice.Text);
        Assert.DoesNotContain(vm.SectionChoices, c => c.Value == Id(oldSection.Id!.Value));
        Assert.Equal("", vm.SectionId);
    }

    [Fact]
    public async Task A_teacher_gets_a_notice_and_nothing_to_choose()
    {
        var admin = _bed.Admin();
        await _bed.BuildBasicAsync(admin);
        var teacher = _bed.Teacher();
        _session.SignIn(new SignedInUser(teacher.UserId, "teacher", "Sample teacher", teacher.Roles, false));

        var vm = NewViewModel();
        await vm.LoadAsync();

        Assert.True(vm.AccessDenied);
        Assert.Equal(ClassImportViewModel.NotAllowedMessage, vm.Error);
        Assert.Empty(vm.SectionChoices);
    }

    // ---- step 1: the file -------------------------------------------------------------------------------------------

    [Fact]
    public async Task Choosing_a_good_file_reads_its_students_and_says_how_many()
    {
        var (vm, _, _) = await ReadyAsync();

        await vm.ChooseFileAsync("bscs-1a.csv", Csv(GoodList));

        Assert.Equal("bscs-1a.csv", vm.FileName);
        Assert.Null(vm.FileProblem);
        Assert.Equal(["2026001", "2026002"], vm.Rows.Select(r => r.StudentNumber));
        Assert.Equal("2 students found in bscs-1a.csv.", vm.FileSummary);
    }

    [Fact]
    public async Task A_file_the_reader_refuses_shows_its_problem_and_no_students()
    {
        var (vm, _, _) = await ReadyAsync();
        await vm.ChooseFileAsync("bscs-1a.csv", Csv(GoodList));

        await vm.ChooseFileAsync("old.xls", new MemoryStream([1, 2, 3]));

        Assert.NotNull(vm.FileProblem);
        Assert.Contains("Save As", vm.FileProblem!.Fix, StringComparison.Ordinal);
        Assert.Empty(vm.Rows);   // the earlier file's students are gone
        Assert.Null(vm.FileSummary);
    }

    [Fact]
    public async Task A_file_over_5_MB_gets_the_readers_size_message()
    {
        var (vm, _, _) = await ReadyAsync();

        await vm.ChooseFileAsync("huge.csv", new MemoryStream(new byte[ClassListFileLimits.MaxBytes + 1]));

        Assert.Equal("The file is too big.", vm.FileProblem?.What);
        Assert.Empty(vm.Rows);
    }

    [Fact]
    public async Task A_file_without_the_two_columns_gets_the_interpreters_message()
    {
        var (vm, _, _) = await ReadyAsync();

        await vm.ChooseFileAsync("list.csv", Csv("Email,Phone\na@b.c,123\n"));

        Assert.Equal("The file has no student list.", vm.FileProblem?.What);
        Assert.Empty(vm.Rows);
    }

    [Fact]
    public async Task Preview_asks_for_a_section_and_a_file_first()
    {
        var (vm, section, _) = await ReadyAsync();

        Assert.False(await vm.PreviewAsync());
        Assert.Equal("Choose a section.", vm.Error);

        vm.SectionId = Id(section);
        Assert.False(await vm.PreviewAsync());
        Assert.Equal("Choose a class-list file.", vm.Error);
        Assert.Equal(ImportStep.Choose, vm.Step);
    }

    // ---- step 2: the preview ----------------------------------------------------------------------------------------

    [Fact]
    public async Task Preview_moves_to_step_2_with_every_row_and_saves_nothing()
    {
        var (vm, section, _) = await ReadyAsync();
        var users = _bed.Count(db => db.Users);
        vm.SectionId = Id(section);
        await vm.ChooseFileAsync("list.csv", Csv("Student number,Name\n2026001,Sample One\nbad number,Has A Space\n"));

        Assert.True(await vm.PreviewAsync());

        Assert.Equal(ImportStep.Preview, vm.Step);
        Assert.Null(vm.Error);
        Assert.Equal([ImportRowOutcome.CreateAndEnrol, ImportRowOutcome.Error], vm.Preview!.Rows.Select(r => r.Outcome));
        Assert.Equal("CS101 · BSCS 1-A (2026-2027 · 1st Semester)", vm.SectionText);
        Assert.Equal(users, _bed.Count(db => db.Users));
    }

    [Fact]
    public void Every_row_error_and_refusal_has_its_own_words()
    {
        var rowWords = Enum.GetValues<ImportRowError>().Select(ClassImportViewModel.Describe).ToList();
        var refusalWords = Enum.GetValues<ImportError>().Select(ClassImportViewModel.Describe).ToList();
        var outcomeWords = Enum.GetValues<ImportRowOutcome>().Select(ClassImportViewModel.OutcomeText).ToList();

        Assert.All(rowWords.Concat(refusalWords).Concat(outcomeWords), w => Assert.False(string.IsNullOrWhiteSpace(w)));
        Assert.Equal(rowWords.Count, rowWords.Distinct().Count());
        Assert.Equal(refusalWords.Count, refusalWords.Distinct().Count());
        Assert.Equal(outcomeWords.Count, outcomeWords.Distinct().Count());
    }

    [Fact]
    public async Task Back_returns_to_step_1_keeping_the_section_and_the_file()
    {
        var (vm, section, _) = await ReadyAsync();
        vm.SectionId = Id(section);
        await vm.ChooseFileAsync("list.csv", Csv(GoodList));
        Assert.True(await vm.PreviewAsync());

        vm.Back();

        Assert.Equal(ImportStep.Choose, vm.Step);
        Assert.Null(vm.Preview);
        Assert.Equal(Id(section), vm.SectionId);
        Assert.Equal(2, vm.Rows.Count);
    }

    [Fact]
    public async Task A_section_archived_since_the_list_was_read_is_refused_in_plain_words()
    {
        var (vm, section, admin) = await ReadyAsync();
        vm.SectionId = Id(section);
        await vm.ChooseFileAsync("list.csv", Csv(GoodList));
        var termId = (await _bed.Service.GetAsync(admin)).Sections.Single().TermId;
        Assert.True((await _bed.Service.SetTermStatusAsync(admin, termId, TermStatus.Archived)).Succeeded);

        Assert.False(await vm.PreviewAsync());

        Assert.Equal(ClassImportViewModel.Describe(ImportError.TermArchived), vm.Error);
        Assert.Equal(ImportStep.Choose, vm.Step);
    }

    // ---- step 3: import and the one-time passwords ------------------------------------------------------------------

    [Fact]
    public async Task Import_creates_the_good_rows_shows_each_new_password_once_and_skips_the_bad_rows()
    {
        var (vm, section, _) = await ReadyAsync();
        vm.SectionId = Id(section);
        await vm.ChooseFileAsync("list.csv", Csv("Student number,Name\n2026001,Sample One\nbad number,Has A Space\n2026002,Sample Two\n"));
        Assert.True(await vm.PreviewAsync());

        Assert.True(await vm.ImportAsync());

        Assert.Equal(ImportStep.Done, vm.Step);
        Assert.Equal(["2026001", "2026002"], vm.Result!.Issued.Select(i => i.Username));
        Assert.All(vm.Result.Issued, i => Assert.False(string.IsNullOrEmpty(i.TemporaryPassword)));
        Assert.Equal("2 accounts made, 2 students enrolled, 1 row skipped.", vm.ResultSummary);
        Assert.Equal(2, _bed.Count(db => db.Enrolments));
    }

    [Fact]
    public async Task Import_of_a_file_where_every_row_is_bad_is_refused_and_stays_on_the_preview()
    {
        var (vm, section, _) = await ReadyAsync();
        vm.SectionId = Id(section);
        await vm.ChooseFileAsync("list.csv", Csv("Student number,Name\nbad number,Has A Space\n"));
        Assert.True(await vm.PreviewAsync());

        Assert.False(await vm.ImportAsync());

        Assert.Equal(ImportStep.Preview, vm.Step);
        Assert.Equal(ClassImportViewModel.Describe(ImportError.NothingToImport), vm.Error);
        Assert.Null(vm.Result);
    }

    [Fact]
    public async Task Done_forgets_the_passwords_and_starts_a_new_import()
    {
        var (vm, section, _) = await ReadyAsync();
        vm.SectionId = Id(section);
        await vm.ChooseFileAsync("list.csv", Csv(GoodList));
        Assert.True(await vm.PreviewAsync());
        Assert.True(await vm.ImportAsync());

        vm.StartOver();

        Assert.Equal(ImportStep.Choose, vm.Step);
        Assert.Null(vm.Result);
        Assert.Null(vm.ResultSummary);
        Assert.Null(vm.Preview);
        Assert.Empty(vm.Rows);
        Assert.Null(vm.FileName);
        Assert.Equal("", vm.SectionId);
        Assert.Single(vm.SectionChoices);
    }

    [Fact]
    public async Task Import_only_runs_from_the_preview_step()
    {
        var (vm, section, _) = await ReadyAsync();
        vm.SectionId = Id(section);
        await vm.ChooseFileAsync("list.csv", Csv(GoodList));

        Assert.False(await vm.ImportAsync());   // still on step 1: nothing was previewed

        Assert.Equal(0, _bed.Count(db => db.Enrolments));
    }
}
