using AdAstra.Application.Accounts;
using AdAstra.Application.SystemSettings;
using AdAstra.Domain;
using AdAstra.IntegrationTests.Academic;
using Xunit;

namespace AdAstra.IntegrationTests.Accounts;

/// <summary>
/// P04-UI-07 (F-ADM-12): the state and rules of the System settings screen, tested without a browser against the REAL
/// service and a real SQLite file. The service's own rules have their own tests; here: what the screen adds (typed text
/// that is not a number, plain-word messages, the saved flag, access for non-administrators). Placeholder names only.
/// </summary>
[Trait("Category", "Integration")]
public sealed class SystemSettingsViewModelTests : IDisposable
{
    private readonly AcademicTestBed _bed = new();
    private readonly CurrentSession _session = new();

    public void Dispose() => _bed.Dispose();

    private SystemSettingsViewModel NewViewModel() =>
        new(new SystemSettingsService(_bed.Factory, new Guard(_bed.Factory, _bed.Clock), _bed.Clock), _session);

    private void SignIn(Actor actor, string username = "admin") =>
        _session.SignIn(new SignedInUser(actor.UserId, username, "Sample " + username, actor.Roles, false));

    private async Task<SystemSettingsViewModel> OpenAsync()
    {
        SignIn(_bed.Admin());
        var vm = NewViewModel();
        await vm.LoadAsync();
        return vm;
    }

    [Fact]
    public async Task The_screen_opens_with_the_saved_values_in_its_fields()
    {
        var vm = await OpenAsync();
        Assert.False(vm.AccessDenied);
        Assert.Equal("", vm.SchoolName);
        Assert.Equal("8", vm.MinimumLength);
        Assert.False(vm.IsChanged);

    }

    [Fact]
    public async Task Editing_a_field_marks_the_form_changed_and_saving_stores_it_and_says_so()
    {
        var vm = await OpenAsync();
        vm.SchoolName = "Sample High School";
        vm.MinimumLength = "12";
        Assert.True(vm.IsChanged);

        Assert.True(await vm.SaveAsync());
        Assert.Equal("Settings saved.", vm.Message);
        Assert.False(vm.IsChanged);

        var reopened = NewViewModel();
        await reopened.LoadAsync();
        Assert.Equal(("Sample High School", "12"), (reopened.SchoolName, reopened.MinimumLength));
    }

    [Theory]
    [InlineData("", "Enter a whole number from 8 to 64.")]
    [InlineData("abc", "Enter a whole number from 8 to 64.")]
    [InlineData("9.5", "Enter a whole number from 8 to 64.")]
    [InlineData("-3", "Enter a whole number from 8 to 64.")]
    [InlineData("+12", "Enter a whole number from 8 to 64.")]
    [InlineData("7", "The shortest allowed is 8 characters.")]
    [InlineData("65", "The longest allowed is 64 characters.")]
    public async Task A_length_that_is_not_allowed_is_explained_beside_its_field_and_nothing_is_saved(string typed, string words)
    {
        var vm = await OpenAsync();
        vm.SchoolName = "Should not be saved";
        vm.MinimumLength = typed;

        Assert.False(await vm.SaveAsync());
        Assert.Equal(words, vm.LengthError);
        Assert.Null(vm.Message);

        var reopened = NewViewModel();
        await reopened.LoadAsync();
        Assert.Equal("", reopened.SchoolName);
    }

    [Fact]
    public async Task A_school_name_over_100_characters_is_explained_beside_its_field()
    {
        var vm = await OpenAsync();
        vm.SchoolName = new string('a', 101);
        Assert.False(await vm.SaveAsync());
        Assert.Equal("Use 100 characters or fewer.", vm.NameError);
        Assert.Null(vm.LengthError);
    }

    [Fact]
    public async Task Spaces_around_a_number_are_ignored()
    {
        var vm = await OpenAsync();
        vm.MinimumLength = "  10 ";
        Assert.True(await vm.SaveAsync());
        Assert.Equal("10", vm.MinimumLength);
    }

    [Fact]
    public async Task Fixing_the_mistake_clears_the_message_and_the_next_save_works()
    {
        var vm = await OpenAsync();
        vm.MinimumLength = "3";
        await vm.SaveAsync();
        Assert.NotNull(vm.LengthError);

        vm.MinimumLength = "9";
        Assert.True(await vm.SaveAsync());
        Assert.Null(vm.LengthError);
    }

    [Fact]
    public async Task Discard_puts_the_saved_values_back()
    {
        var vm = await OpenAsync();
        vm.SchoolName = "Typed but not saved";
        vm.MinimumLength = "abc";
        await vm.SaveAsync();

        vm.Discard();
        Assert.Equal(("", "8"), (vm.SchoolName, vm.MinimumLength));
        Assert.Null(vm.LengthError);
        Assert.False(vm.IsChanged);
    }

    [Fact]
    public async Task A_teacher_who_opens_the_screen_is_refused_and_can_save_nothing()
    {
        SignIn(_bed.Teacher(), "teacher");
        var vm = NewViewModel();
        await vm.LoadAsync();
        Assert.True(vm.AccessDenied);
        Assert.Equal(SystemSettingsViewModel.NotAllowedMessage, vm.Message);

        vm.SchoolName = "Nope";
        Assert.False(await vm.SaveAsync());
        Assert.Equal(0, _bed.Count(db => db.SystemSettings));
    }

    [Fact]
    public async Task Nobody_signed_in_is_refused_too()
    {
        var vm = NewViewModel();
        await vm.LoadAsync();
        Assert.True(vm.AccessDenied);
    }
}
