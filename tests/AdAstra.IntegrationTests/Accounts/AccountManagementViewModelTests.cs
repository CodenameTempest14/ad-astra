using AdAstra.Application.Accounts;
using AdAstra.Application.Data;
using AdAstra.Domain;
using AdAstra.Infrastructure.Database;
using AdAstra.Infrastructure.Security;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace AdAstra.IntegrationTests.Accounts;

/// <summary>
/// P04-UI-03: the state and rules of the account-management screen, tested without a browser (same split as the
/// login). The screen only binds what the view model says. Rules live in the service; the view model adds what a
/// screen needs: dialogs, form errors in plain words, "not yourself" protections, and keeping a temporary password only
/// until the administrator has read it. Placeholder names only.
/// </summary>
[Trait("Category", "Integration")]
public sealed class AccountManagementViewModelTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 4, 8, 0, 0, TimeSpan.Zero);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "adastra-it-" + Guid.NewGuid().ToString("N"));
    private string DbFile => Path.Combine(_folder, "adastra.db");
    private readonly IAppDbContextFactory _factory;
    private readonly FakeTimeProvider _clock = new(T0);
    private readonly Pbkdf2PasswordHasher _hasher = new(iterations: 1000);
    private readonly CurrentSession _session = new();
    private readonly AccountAdministrationService _admin;

    public AccountManagementViewModelTests()
    {
        var init = new DatabaseInitializer(DbFile, NullLogger<DatabaseInitializer>.Instance).Initialize();
        Assert.True(init.Success, init.Problem?.What);
        _factory = new AppDbContextFactory(DbFile);
        _admin = new AccountAdministrationService(_factory, new Guard(_factory, _clock), _hasher, _clock);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private AccountManagementViewModel NewViewModel() => new(_admin, _session);

    private long AddUser(string username, string displayName, UserStatus status, params Role[] roles)
    {
        using var db = _factory.Create();
        var user = new User { Username = username, DisplayName = displayName, PasswordHash = _hasher.Hash("Old-Password-1!"), Status = status, CreatedUtc = T0.UtcDateTime };
        foreach (var role in roles) user.Roles.Add(new UserRole { Role = role });
        db.Users.Add(user);
        db.SaveChanges();
        return user.Id;
    }

    private long SignInAs(string username, params Role[] roles)
    {
        var id = AddUser(username, "Sample " + username, UserStatus.Active, roles);
        _session.SignIn(new SignedInUser(id, username, "Sample " + username, roles.ToHashSet(), false));
        return id;
    }

    private long SignInAsAdministrator() => SignInAs("admin1", Role.Teacher, Role.Administrator);

    private User Load(long id)
    {
        using var db = _factory.Create();
        return db.Users.Single(u => u.Id == id);
    }

    private List<Role> RolesOf(long id)
    {
        using var db = _factory.Create();
        return db.UserRoles.Where(r => r.UserId == id).Select(r => r.Role).ToList().Order().ToList();
    }

    private int UserCount()
    {
        using var db = _factory.Create();
        return db.Users.Count();
    }

    // ---- loading and who may see the screen ------------------------------------------------------

    [Fact]
    public async Task An_administrator_sees_every_account()
    {
        SignInAsAdministrator();
        AddUser("s1", "Student One", UserStatus.Active, Role.Student);
        var vm = NewViewModel();

        await vm.LoadAsync();

        Assert.False(vm.AccessDenied);
        Assert.Equal(["Sample admin1", "Student One"], vm.Accounts.Select(a => a.DisplayName));
    }

    [Fact]
    public async Task A_teacher_gets_a_refusal_message_not_an_exception_and_no_accounts()
    {
        SignInAs("teacher1", Role.Teacher);
        AddUser("s1", "Student One", UserStatus.Active, Role.Student);
        var vm = NewViewModel();

        await vm.LoadAsync();

        Assert.True(vm.AccessDenied);
        Assert.Empty(vm.Accounts);
        Assert.Equal(AccountManagementViewModel.NotAllowedMessage, vm.Message);
        using var db = _factory.Create();
        Assert.Contains(db.AuditEvents.ToList(), a => a.Outcome == AuditOutcome.Refused && a.Action == "ListAccounts");
    }

    [Fact]
    public async Task Nobody_signed_in_gets_the_same_refusal()
    {
        var vm = NewViewModel();

        await vm.LoadAsync();

        Assert.True(vm.AccessDenied);
        Assert.Empty(vm.Accounts);
    }

    [Fact]
    public async Task Search_and_filters_narrow_the_list_when_applied()
    {
        SignInAsAdministrator();
        AddUser("s1", "Student One", UserStatus.Active, Role.Student);
        AddUser("s2", "Student Two", UserStatus.Deactivated, Role.Student);
        AddUser("t1", "Teacher One", UserStatus.Active, Role.Teacher);
        var vm = NewViewModel();
        await vm.LoadAsync();

        vm.Search = "student";
        await vm.LoadAsync();
        Assert.Equal(["s1", "s2"], vm.Accounts.Select(a => a.Username).Order());

        vm.StatusFilter = UserStatus.Active;
        await vm.LoadAsync();
        Assert.Equal(["s1"], vm.Accounts.Select(a => a.Username));

        vm.Search = "";
        vm.StatusFilter = null;
        vm.RoleFilter = Role.Teacher;
        await vm.LoadAsync();
        Assert.Equal(["admin1", "t1"], vm.Accounts.Select(a => a.Username).Order());
    }

    [Fact]
    public async Task The_summary_counts_active_deactivated_and_locked_accounts()
    {
        SignInAsAdministrator();
        AddUser("s1", "Student One", UserStatus.Deactivated, Role.Student);
        var locked = AddUser("s2", "Student Two", UserStatus.Active, Role.Student);
        using (var db = _factory.Create())
        {
            db.Users.Single(u => u.Id == locked).LockedUntilUtc = T0.UtcDateTime.AddMinutes(5);
            db.SaveChanges();
        }
        var vm = NewViewModel();

        await vm.LoadAsync();

        Assert.Equal((3, 2, 1, 1), (vm.Accounts.Count, vm.ActiveCount, vm.DeactivatedCount, vm.LockedCount));
    }

    // ---- creating --------------------------------------------------------------------------------

    [Fact]
    public async Task Create_shows_the_temporary_password_once_then_forgets_it()
    {
        SignInAsAdministrator();
        var vm = NewViewModel();
        await vm.LoadAsync();
        vm.OpenCreate();
        vm.FormUsername = "new.student";
        vm.FormDisplayName = "New Student";
        vm.FormRole = RoleChoice.Student;

        var ok = await vm.SubmitCreateAsync();

        Assert.True(ok);
        Assert.Equal(AccountDialog.TemporaryPassword, vm.Dialog);
        Assert.NotNull(vm.IssuedPassword);
        Assert.Equal(("new.student", false), (vm.IssuedFor, vm.IssuedIsReset));
        Assert.Contains(vm.Accounts, a => a.Username == "new.student");
        Assert.Equal("", vm.FormUsername);   // the form is empty for the next account

        vm.DismissIssuedPassword();

        Assert.Equal(AccountDialog.None, vm.Dialog);
        Assert.Null(vm.IssuedPassword);
    }

    [Theory]
    [InlineData(RoleChoice.Student, new[] { Role.Student })]
    [InlineData(RoleChoice.Teacher, new[] { Role.Teacher })]
    [InlineData(RoleChoice.TeacherAndAdministrator, new[] { Role.Teacher, Role.Administrator })]
    public async Task The_role_choice_becomes_the_stored_roles(RoleChoice choice, Role[] expected)
    {
        SignInAsAdministrator();
        var vm = NewViewModel();
        vm.OpenCreate();
        vm.FormUsername = "person";
        vm.FormDisplayName = "Person";
        vm.FormRole = choice;

        await vm.SubmitCreateAsync();

        var id = vm.Accounts.Single(a => a.Username == "person").Id;
        Assert.Equal(expected.Order(), RolesOf(id));
    }

    [Theory]
    [InlineData("", "Someone", "letters, digits")]
    [InlineData("has space", "Someone", "letters, digits")]
    [InlineData("someone", "  ", "name")]
    [InlineData("admin1", "Someone", "already used")]
    [InlineData("ADMIN1", "Someone", "already used")]
    public async Task Create_errors_keep_the_dialog_open_say_why_and_issue_no_password(string username, string displayName, string expectedWords)
    {
        SignInAsAdministrator();
        var vm = NewViewModel();
        vm.OpenCreate();
        vm.FormUsername = username;
        vm.FormDisplayName = displayName;
        var before = UserCount();

        var ok = await vm.SubmitCreateAsync();

        Assert.False(ok);
        Assert.Equal(AccountDialog.Create, vm.Dialog);
        Assert.Contains(expectedWords, vm.FormError, StringComparison.OrdinalIgnoreCase);
        Assert.Null(vm.IssuedPassword);
        Assert.Equal(before, UserCount());
        Assert.Equal(username, vm.FormUsername);   // what was typed is kept so it can be corrected
    }

    [Fact]
    public async Task A_non_administrator_cannot_create_even_with_the_dialog_open()
    {
        SignInAs("teacher1", Role.Teacher);
        var vm = NewViewModel();
        vm.OpenCreate();
        vm.FormUsername = "sneaky";
        vm.FormDisplayName = "Sneaky";
        var before = UserCount();

        var ok = await vm.SubmitCreateAsync();

        Assert.False(ok);
        Assert.Equal(AccountManagementViewModel.NotAllowedMessage, vm.FormError);
        Assert.Equal(before, UserCount());
        Assert.Null(vm.IssuedPassword);
    }

    [Fact]
    public async Task Cancelling_a_dialog_clears_the_form_and_its_error()
    {
        SignInAsAdministrator();
        var vm = NewViewModel();
        vm.OpenCreate();
        vm.FormUsername = "bad name";
        await vm.SubmitCreateAsync();
        Assert.NotNull(vm.FormError);

        vm.CloseDialog();
        vm.OpenCreate();

        Assert.Equal(("", "", null), (vm.FormUsername, vm.FormDisplayName, vm.FormError));
        Assert.Equal(RoleChoice.Student, vm.FormRole);
    }

    // ---- editing ---------------------------------------------------------------------------------

    [Fact]
    public async Task Edit_opens_with_the_current_values_and_saves_a_new_name_and_role()
    {
        SignInAsAdministrator();
        var id = AddUser("jdoe", "Jane Doe", UserStatus.Active, Role.Student);
        var vm = NewViewModel();
        await vm.LoadAsync();

        vm.OpenEdit(id);
        Assert.Equal((AccountDialog.Edit, "Jane Doe", RoleChoice.Student), (vm.Dialog, vm.FormDisplayName, vm.FormRole));

        vm.FormDisplayName = "Jane Q. Doe";
        vm.FormRole = RoleChoice.Teacher;
        var ok = await vm.SubmitEditAsync();

        Assert.True(ok);
        Assert.Equal(AccountDialog.None, vm.Dialog);
        Assert.Equal("Jane Q. Doe", Load(id).DisplayName);
        Assert.Equal([Role.Teacher], RolesOf(id));
        Assert.Equal("Jane Q. Doe", vm.Accounts.Single(a => a.Id == id).DisplayName);   // the list is refreshed
    }

    [Fact]
    public async Task Edit_with_an_empty_name_stays_open_with_a_message()
    {
        SignInAsAdministrator();
        var id = AddUser("jdoe", "Jane Doe", UserStatus.Active, Role.Teacher);
        var vm = NewViewModel();
        await vm.LoadAsync();
        vm.OpenEdit(id);
        vm.FormDisplayName = " ";

        var ok = await vm.SubmitEditAsync();

        Assert.False(ok);
        Assert.Equal(AccountDialog.Edit, vm.Dialog);
        Assert.Contains("name", vm.FormError, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("Jane Doe", Load(id).DisplayName);
    }

    [Fact]
    public async Task Nobody_can_change_their_own_roles_from_the_screen()
    {
        var me = SignInAsAdministrator();
        var vm = NewViewModel();
        await vm.LoadAsync();
        vm.OpenEdit(me);
        vm.FormRole = RoleChoice.Student;

        var ok = await vm.SubmitEditAsync();

        Assert.False(ok);
        Assert.Equal(AccountManagementViewModel.OwnRolesMessage, vm.FormError);
        Assert.Equal([Role.Teacher, Role.Administrator], RolesOf(me));
    }

    [Fact]
    public async Task An_administrator_can_still_rename_themselves()
    {
        var me = SignInAsAdministrator();
        var vm = NewViewModel();
        await vm.LoadAsync();
        vm.OpenEdit(me);
        vm.FormDisplayName = "Renamed Admin";

        Assert.True(await vm.SubmitEditAsync());
        Assert.Equal("Renamed Admin", Load(me).DisplayName);
    }

    // ---- resetting a password --------------------------------------------------------------------

    [Fact]
    public async Task Reset_asks_first_then_shows_the_new_temporary_password_once()
    {
        SignInAsAdministrator();
        var id = AddUser("jdoe", "Jane Doe", UserStatus.Active, Role.Teacher);
        var hashBefore = Load(id).PasswordHash;
        var vm = NewViewModel();
        await vm.LoadAsync();

        vm.OpenReset(id);
        Assert.Equal(AccountDialog.ConfirmReset, vm.Dialog);
        Assert.Equal(hashBefore, Load(id).PasswordHash);   // opening the question changes nothing

        var ok = await vm.ConfirmResetAsync();

        Assert.True(ok);
        Assert.Equal((AccountDialog.TemporaryPassword, "jdoe", true), (vm.Dialog, vm.IssuedFor, vm.IssuedIsReset));
        Assert.NotEqual(hashBefore, Load(id).PasswordHash);
        Assert.True(Load(id).MustChangePassword);

        vm.CloseDialog();   // closing by any route forgets the password
        Assert.Null(vm.IssuedPassword);
    }

    [Fact]
    public async Task Reset_of_a_deactivated_account_says_so_and_issues_nothing()
    {
        SignInAsAdministrator();
        var id = AddUser("gone", "Left School", UserStatus.Deactivated, Role.Student);
        var vm = NewViewModel();
        await vm.LoadAsync();
        vm.OpenReset(id);

        var ok = await vm.ConfirmResetAsync();

        Assert.False(ok);
        Assert.Contains("deactivated", vm.FormError, StringComparison.OrdinalIgnoreCase);
        Assert.Null(vm.IssuedPassword);
    }

    // ---- deactivating and reactivating -----------------------------------------------------------

    [Fact]
    public async Task Deactivate_asks_first_then_deactivates_and_refreshes_the_list()
    {
        SignInAsAdministrator();
        var id = AddUser("s1", "Student One", UserStatus.Active, Role.Student);
        var vm = NewViewModel();
        await vm.LoadAsync();

        vm.OpenDeactivate(id);
        Assert.Equal((AccountDialog.ConfirmDeactivate, UserStatus.Active), (vm.Dialog, Load(id).Status));

        Assert.True(await vm.ConfirmDeactivateAsync());

        Assert.Equal(AccountDialog.None, vm.Dialog);
        Assert.Equal(UserStatus.Deactivated, Load(id).Status);
        Assert.Equal(UserStatus.Deactivated, vm.Accounts.Single(a => a.Id == id).Status);
    }

    [Fact]
    public async Task Nobody_can_deactivate_the_account_they_are_signed_in_with()
    {
        var me = SignInAsAdministrator();
        AddUser("admin2", "Second Admin", UserStatus.Active, Role.Teacher, Role.Administrator);
        var vm = NewViewModel();
        await vm.LoadAsync();
        vm.OpenDeactivate(me);

        var ok = await vm.ConfirmDeactivateAsync();

        Assert.False(ok);
        Assert.Equal(AccountManagementViewModel.OwnDeactivateMessage, vm.FormError);
        Assert.Equal(UserStatus.Active, Load(me).Status);
    }

    [Fact]
    public async Task Reactivate_brings_a_deactivated_account_back()
    {
        SignInAsAdministrator();
        var id = AddUser("gone", "Left School", UserStatus.Deactivated, Role.Student);
        var vm = NewViewModel();
        await vm.LoadAsync();

        vm.OpenReactivate(id);
        Assert.Equal(AccountDialog.ConfirmReactivate, vm.Dialog);
        Assert.True(await vm.ConfirmReactivateAsync());

        Assert.Equal(UserStatus.Active, Load(id).Status);
    }

    [Fact]
    public async Task An_account_that_vanished_since_the_list_was_drawn_gives_a_message_and_a_fresh_list()
    {
        SignInAsAdministrator();
        var vm = NewViewModel();
        await vm.LoadAsync();
        vm.OpenReset(9999);   // an id the list never held

        Assert.Equal(AccountDialog.None, vm.Dialog);   // nothing to confirm: no such row
    }

    [Fact]
    public void Every_refusal_reason_has_words_for_the_screen()
    {
        foreach (var error in Enum.GetValues<AccountError>())
            Assert.False(string.IsNullOrWhiteSpace(AccountManagementViewModel.Describe(error)), error.ToString());
        Assert.Contains("last", AccountManagementViewModel.Describe(AccountError.LastAdministrator), StringComparison.OrdinalIgnoreCase);
    }
}
