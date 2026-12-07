using AdAstra.Application;
using AdAstra.Application.Accounts;
using AdAstra.Application.Backup;
using AdAstra.Domain;
using Xunit;

namespace AdAstra.UnitTests.Application;

/// <summary>
/// P04-UI-04: the rules of the backup &amp; restore screen, tested without a browser against a fake <see cref="IBackupService"/>
/// (the real service is covered by BackupRestoreTests on real SQLite files; the real window by app-backup).
/// The service is the authority; these tests cover what the screen adds: the typed-word confirmation, plain messages,
/// the safety-copy label and no double clicks. Placeholder names only.
/// </summary>
[Trait("Category", "Fast")]
public sealed class BackupRestoreViewModelTests
{
    private static readonly SignedInUser Admin = new(1, "admin1", "Sample Admin", new HashSet<Role> { Role.Teacher, Role.Administrator }, false);
    private static readonly SignedInUser Teacher = new(2, "teacher1", "Sample Teacher", new HashSet<Role> { Role.Teacher }, false);

    private sealed class FakeBackups : IBackupService
    {
        public List<BackupFile> Files { get; } = [];
        public int ListCalls;
        public int CreateCalls;
        public List<string> Restored { get; } = [];
        public Actor? LastActor;
        public UserFacingProblem? CreateProblem;
        public UserFacingProblem? RestoreProblem;
        public bool Refuse;
        public bool ListThrows;
        public TaskCompletionSource? Gate;

        public async Task<BackupResult> CreateBackupAsync(Actor? actor)
        {
            CreateCalls++;
            LastActor = actor;
            if (Gate is not null) await Gate.Task;
            if (Refuse) throw new NotAuthorizedException(Permission.ManageBackups);
            if (CreateProblem is not null) return new BackupResult(null, CreateProblem);
            var path = @"C:\data\backups\adastra-20261204T090000Z.db";
            Files.Add(new BackupFile(path, new DateTime(2026, 12, 4, 9, 0, 0, DateTimeKind.Utc), 4096));
            return new BackupResult(path, null);
        }

        public Task<BackupResult> CreateScheduledBackupAsync() => throw new NotSupportedException("the screen never asks for a scheduled backup");

        public IReadOnlyList<BackupFile> ListBackups()
        {
            ListCalls++;
            if (ListThrows) throw new UnauthorizedAccessException("Access to the path is denied.");
            return Files.OrderByDescending(f => f.Path, StringComparer.Ordinal).ToList();
        }

        public Task<RestoreResult> RestoreAsync(Actor? actor, string backupFile)
        {
            LastActor = actor;
            Restored.Add(backupFile);
            if (Refuse) throw new NotAuthorizedException(Permission.ManageBackups);
            return Task.FromResult(RestoreProblem is not null
                ? new RestoreResult(null, RestoreProblem)
                : new RestoreResult(@"C:\data\backups\adastra-20261204T091500Z-before-restore.db", null));
        }
    }

    private readonly FakeBackups _backups = new();
    private readonly CurrentSession _session = new();

    private BackupRestoreViewModel NewViewModel(SignedInUser? user = null)
    {
        if (user is not null) _session.SignIn(user);
        return new BackupRestoreViewModel(_backups, _session);
    }

    private void AddFile(string name, long size = 2048) =>
        _backups.Files.Add(new BackupFile(@"C:\data\backups\" + name, new DateTime(2026, 12, 3, 8, 0, 0, DateTimeKind.Utc), size));

    private static readonly UserFacingProblem SomeProblem = new("The backup could not be made.", "the disk is full", "Free some space and try again.");

    // ---- the list --------------------------------------------------------------------------------

    [Fact]
    public async Task An_administrator_sees_the_backups_newest_first()
    {
        AddFile("adastra-20261201T080000Z.db");
        AddFile("adastra-20261203T080000Z.db");
        var vm = NewViewModel(Admin);

        await vm.LoadAsync();

        Assert.False(vm.AccessDenied);
        Assert.Equal(["adastra-20261203T080000Z.db", "adastra-20261201T080000Z.db"], vm.Rows.Select(r => r.Name));
    }

    [Fact]
    public async Task A_before_restore_file_is_labelled_as_a_safety_copy()
    {
        AddFile("adastra-20261203T080000Z.db");
        AddFile("adastra-20261203T081500Z-before-restore.db");
        var vm = NewViewModel(Admin);

        await vm.LoadAsync();

        Assert.Equal(BackupKind.SafetyCopy, vm.Rows.Single(r => r.Name.EndsWith("-before-restore.db")).Kind);
        Assert.Equal(BackupKind.Backup, vm.Rows.Single(r => !r.Name.EndsWith("-before-restore.db")).Kind);
    }

    [Fact]
    public async Task A_teacher_is_denied_and_the_folder_is_never_listed()
    {
        AddFile("adastra-20261203T080000Z.db");
        var vm = NewViewModel(Teacher);

        await vm.LoadAsync();

        Assert.True(vm.AccessDenied);
        Assert.Empty(vm.Rows);
        Assert.Equal(0, _backups.ListCalls);
        Assert.Equal(BackupRestoreViewModel.NotAllowedMessage, vm.Message);
        Assert.True(vm.MessageIsError);
    }

    [Fact]
    public async Task Nobody_signed_in_is_denied()
    {
        var vm = NewViewModel();

        await vm.LoadAsync();

        Assert.True(vm.AccessDenied);
        Assert.Equal(0, _backups.ListCalls);
    }

    [Fact]
    public async Task An_unreadable_folder_is_explained_not_thrown()
    {
        _backups.ListThrows = true;
        var vm = NewViewModel(Admin);

        await vm.LoadAsync();

        Assert.Empty(vm.Rows);
        Assert.Equal("The backup folder could not be read.", vm.Problem?.What);
    }

    // ---- making a backup -------------------------------------------------------------------------

    [Fact]
    public async Task Making_a_backup_calls_the_service_as_the_signed_in_person_and_shows_the_new_file()
    {
        var vm = NewViewModel(Admin);
        await vm.LoadAsync();

        var ok = await vm.CreateBackupAsync();

        Assert.True(ok);
        Assert.Equal(1, _backups.CreateCalls);
        Assert.Equal(Admin.UserId, _backups.LastActor?.UserId);
        Assert.Equal(["adastra-20261204T090000Z.db"], vm.Rows.Select(r => r.Name));
        Assert.Contains("adastra-20261204T090000Z.db", vm.Message);
        Assert.False(vm.MessageIsError);
        Assert.Null(vm.Problem);
    }

    [Fact]
    public async Task A_failed_backup_shows_what_why_and_fix_and_no_success_message()
    {
        _backups.CreateProblem = SomeProblem;
        var vm = NewViewModel(Admin);
        await vm.LoadAsync();

        var ok = await vm.CreateBackupAsync();

        Assert.False(ok);
        Assert.Same(SomeProblem, vm.Problem);
        Assert.Null(vm.Message);
        Assert.Empty(vm.Rows);
    }

    [Fact]
    public async Task A_refused_backup_says_so_in_plain_words()
    {
        _backups.Refuse = true;
        var vm = NewViewModel(Admin);
        await vm.LoadAsync();

        var ok = await vm.CreateBackupAsync();

        Assert.False(ok);
        Assert.Equal(BackupRestoreViewModel.NotAllowedMessage, vm.Message);
        Assert.True(vm.MessageIsError);
    }

    [Fact]
    public async Task A_second_click_while_the_backup_is_running_does_nothing()
    {
        _backups.Gate = new TaskCompletionSource();
        var vm = NewViewModel(Admin);
        await vm.LoadAsync();

        var first = vm.CreateBackupAsync();
        Assert.True(vm.Busy);
        var second = vm.CreateBackupAsync();
        _backups.Gate.SetResult();
        await first;

        Assert.False(await second);
        Assert.Equal(1, _backups.CreateCalls);
        Assert.False(vm.Busy);
    }

    [Fact]
    public async Task A_new_backup_clears_the_old_failure()
    {
        _backups.CreateProblem = SomeProblem;
        var vm = NewViewModel(Admin);
        await vm.LoadAsync();
        await vm.CreateBackupAsync();
        _backups.CreateProblem = null;

        await vm.CreateBackupAsync();

        Assert.Null(vm.Problem);
    }

    // ---- restoring: the typed-word confirmation --------------------------------------------------

    private async Task<BackupRestoreViewModel> WithOneBackup()
    {
        AddFile("adastra-20261203T080000Z.db");
        var vm = NewViewModel(Admin);
        await vm.LoadAsync();
        return vm;
    }

    [Fact]
    public async Task Choosing_restore_opens_the_confirmation_for_that_file_with_the_word_empty()
    {
        var vm = await WithOneBackup();

        vm.OpenRestore("adastra-20261203T080000Z.db");

        Assert.Equal(BackupDialog.ConfirmRestore, vm.Dialog);
        Assert.Equal("adastra-20261203T080000Z.db", vm.Target?.Name);
        Assert.Equal("", vm.ConfirmText);
        Assert.False(vm.RestoreUnlocked);
    }

    [Fact]
    public async Task A_file_that_is_not_in_the_list_opens_nothing()
    {
        var vm = await WithOneBackup();

        vm.OpenRestore("somewhere-else.db");

        Assert.Equal(BackupDialog.None, vm.Dialog);
        Assert.Null(vm.Target);
    }

    [Theory]
    [InlineData("")]
    [InlineData("REST")]
    [InlineData("RESTORE NOW")]
    [InlineData("yes")]
    public async Task Without_the_exact_word_the_restore_stays_locked_and_the_service_is_never_called(string typed)
    {
        var vm = await WithOneBackup();
        vm.OpenRestore("adastra-20261203T080000Z.db");
        vm.ConfirmText = typed;

        var ok = await vm.ConfirmRestoreAsync();

        Assert.False(vm.RestoreUnlocked);
        Assert.False(ok);
        Assert.Empty(_backups.Restored);
        Assert.Equal(BackupDialog.ConfirmRestore, vm.Dialog);
        Assert.NotNull(vm.DialogError);
    }

    [Theory]
    [InlineData("RESTORE")]
    [InlineData("restore")]
    [InlineData("  Restore  ")]
    public async Task The_word_is_accepted_in_any_case_and_ignoring_spaces(string typed)
    {
        var vm = await WithOneBackup();
        vm.OpenRestore("adastra-20261203T080000Z.db");

        vm.ConfirmText = typed;

        Assert.True(vm.RestoreUnlocked);
    }

    [Fact]
    public async Task Confirming_restores_exactly_the_chosen_file_and_reports_the_safety_copy()
    {
        AddFile("adastra-20261205T080000Z.db");
        var vm = await WithOneBackup();   // list: ...1205 first, ...1203 second
        vm.OpenRestore("adastra-20261203T080000Z.db");
        vm.ConfirmText = "RESTORE";

        var ok = await vm.ConfirmRestoreAsync();

        Assert.True(ok);
        Assert.Equal([@"C:\data\backups\adastra-20261203T080000Z.db"], _backups.Restored);
        Assert.Equal(Admin.UserId, _backups.LastActor?.UserId);
        Assert.True(vm.Restored);
        Assert.Equal(BackupDialog.None, vm.Dialog);
        Assert.Contains("adastra-20261204T091500Z-before-restore.db", vm.Message);
        Assert.False(vm.MessageIsError);
    }

    [Fact]
    public async Task A_refused_file_keeps_the_dialog_open_with_the_reason_and_nothing_is_marked_restored()
    {
        var vm = await WithOneBackup();
        _backups.RestoreProblem = new UserFacingProblem("That backup cannot be restored.", "the file is damaged", "Choose another backup.");
        vm.OpenRestore("adastra-20261203T080000Z.db");
        vm.ConfirmText = "RESTORE";

        var ok = await vm.ConfirmRestoreAsync();

        Assert.False(ok);
        Assert.False(vm.Restored);
        Assert.Equal(BackupDialog.ConfirmRestore, vm.Dialog);
        Assert.Same(_backups.RestoreProblem, vm.Problem);
    }

    [Fact]
    public async Task A_refused_restore_says_so_in_plain_words_inside_the_dialog()
    {
        var vm = await WithOneBackup();
        _backups.Refuse = true;
        vm.OpenRestore("adastra-20261203T080000Z.db");
        vm.ConfirmText = "RESTORE";

        var ok = await vm.ConfirmRestoreAsync();

        Assert.False(ok);
        Assert.Equal(BackupRestoreViewModel.NotAllowedMessage, vm.DialogError);
        Assert.False(vm.Restored);
    }

    [Fact]
    public async Task Closing_the_dialog_forgets_the_typed_word_and_the_target()
    {
        var vm = await WithOneBackup();
        vm.OpenRestore("adastra-20261203T080000Z.db");
        vm.ConfirmText = "RESTORE";

        vm.CloseDialog();

        Assert.Equal(BackupDialog.None, vm.Dialog);
        Assert.Null(vm.Target);
        Assert.Equal("", vm.ConfirmText);
        Assert.Null(vm.DialogError);
    }

    [Fact]
    public async Task Reopening_the_dialog_does_not_remember_an_earlier_word()
    {
        var vm = await WithOneBackup();
        vm.OpenRestore("adastra-20261203T080000Z.db");
        vm.ConfirmText = "RESTORE";
        vm.CloseDialog();

        vm.OpenRestore("adastra-20261203T080000Z.db");

        Assert.False(vm.RestoreUnlocked);
    }

    // ---- sizes -----------------------------------------------------------------------------------

    [Theory]
    [InlineData(0, "0 B")]
    [InlineData(900, "900 B")]
    [InlineData(1536, "1.5 KB")]
    [InlineData(5 * 1024 * 1024, "5.0 MB")]
    public void Sizes_read_in_plain_units(long bytes, string expected) =>
        Assert.Equal(expected, BackupRestoreViewModel.SizeText(bytes));
}
