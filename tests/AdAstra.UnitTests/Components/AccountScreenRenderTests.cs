using AdAstra.Application.Accounts;
using AdAstra.Domain;
using AdAstra.UI.Components.Account;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using Xunit;

namespace AdAstra.UnitTests.Components;

/// <summary>
/// P04-UI-03: what a screenshot compare cannot see about the account screen. Each test fails if the component stops saying
/// the thing: roles as words, the one-time password never anywhere except the read-only box, no password input on create,
/// the username locked on edit, errors as an alert, closed dialogs drawing nothing.
/// </summary>
[Trait("Category", "Fast")]
public sealed class AccountScreenRenderTests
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

    private static AccountSummary Row(long id, string name, string user, UserStatus status = UserStatus.Active, bool locked = false, bool must = false,
        params Role[] roles) =>
        new(id, user, name, (roles.Length == 0 ? [Role.Student] : roles).ToHashSet(), status, locked, must, null);

    // ---- filter bar -------------------------------------------------------------------------------

    [Fact]
    public void The_filter_bar_shows_the_count_the_search_box_and_two_filters_but_no_Clear_button_until_a_filter_is_set()
    {
        var html = Render<AccountFilterBar>(new() { ["CountText"] = "132 accounts", ["HasFilters"] = false });

        Assert.Contains("132 accounts", html);
        Assert.Contains("id=\"accounts-search\"", html);
        Assert.Contains("id=\"accounts-role\"", html);
        Assert.Contains("id=\"accounts-status\"", html);
        Assert.DoesNotContain("Clear filters", html);
    }

    [Fact]
    public void With_a_filter_set_Clear_filters_appears_and_the_chosen_options_are_selected()
    {
        var html = Render<AccountFilterBar>(new() { ["CountText"] = "2 accounts match", ["HasFilters"] = true, ["RoleValue"] = "Student", ["StatusValue"] = "Deactivated", ["Search"] = "sample" });

        Assert.Contains("Clear filters", html);
        Assert.Contains("value=\"sample\"", html);
        Assert.Matches("<option value=\"Student\"[^>]*selected", html);
        Assert.Matches("<option value=\"Deactivated\"[^>]*selected", html);
    }

    // ---- list table -------------------------------------------------------------------------------

    [Fact]
    public void Each_account_is_a_row_with_name_username_roles_as_words_and_one_status_word()
    {
        var html = Render<AccountListTable>(new()
        {
            ["Accounts"] = new[]
            {
                Row(1, "Sample Administrator", "admin.sample", roles: [Role.Teacher, Role.Administrator]),
                Row(2, "Sample Student 02", "2026-00002", locked: true),
                Row(3, "Sample Student 03", "2026-00003", must: true),
                Row(4, "Sample Student 04", "2026-00004", status: UserStatus.Deactivated),
            },
            ["CurrentUserId"] = (long?)1,
        });

        foreach (var text in new[] { "Sample Administrator", "admin.sample", "2026-00002", "Administrator", "Teacher", "Student", "Active", "Locked", "Must change password", "Deactivated", "Never" })
            Assert.Contains(text, html);
        Assert.Equal(4, System.Text.RegularExpressions.Regex.Matches(html, "data-account-id=").Count);
    }

    [Fact]
    public void Roles_and_status_are_words_never_colour_alone_and_Locked_has_an_icon()
    {
        var html = Render<AccountListTable>(new() { ["Accounts"] = new[] { Row(2, "S", "u", locked: true) } });

        Assert.Contains("Locked</span>", html);
        Assert.Contains("badge bg-warning-lt", html);
        Assert.Contains("<svg", html);
    }

    [Fact]
    public void The_signed_in_account_is_marked_you_and_a_deactivated_name_is_dimmed()
    {
        var html = Render<AccountListTable>(new()
        {
            ["Accounts"] = new[] { Row(1, "Me Myself", "me"), Row(4, "Gone Person", "gone", status: UserStatus.Deactivated) },
            ["CurrentUserId"] = (long?)1,
        });

        Assert.Contains("(you)", html);
        Assert.Contains("text-secondary\">Gone Person", html);
    }

    [Fact]
    public void A_locked_row_has_Reset_password_inline_instead_of_Edit_and_every_row_has_a_More_actions_button()
    {
        var html = Render<AccountListTable>(new() { ["Accounts"] = new[] { Row(2, "Locked One", "l", locked: true), Row(3, "Fine One", "f") } });

        Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, "data-action=\"reset-inline\""));
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, "data-action=\"edit\""));
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(html, "aria-label=\"More actions\"").Count);
    }

    [Fact]
    public void Roles_are_separated_so_two_badges_never_touch()
    {
        var html = Render<AccountListTable>(new() { ["Accounts"] = new[] { Row(1, "A", "a", roles: [Role.Teacher, Role.Administrator]) } });

        Assert.Contains("d-flex gap-1", html.Substring(html.IndexOf("Administrator", StringComparison.Ordinal) - 120, 120));
    }

    // ---- create / edit dialog ---------------------------------------------------------------------

    [Fact]
    public void A_closed_dialog_draws_nothing()
    {
        Assert.Equal("", Render<AccountFormDialog>(new() { ["Open"] = false }).Trim());
        Assert.Equal("", Render<AccountConfirmDialog>(new() { ["Open"] = false }).Trim());
        Assert.Equal("", Render<TemporaryPasswordDialog>(new() { ["Open"] = false }).Trim());
    }

    [Fact]
    public void Create_asks_for_name_username_and_one_role_and_has_no_password_box()
    {
        var html = Render<AccountFormDialog>(new() { ["Open"] = true, ["IsEdit"] = false, ["Role"] = RoleChoice.Student });

        Assert.Contains("New account", html);
        Assert.Contains("Create account", html);
        Assert.Contains("id=\"account-name\"", html);
        Assert.Contains("id=\"account-username\"", html);
        Assert.DoesNotContain("readonly", html);
        Assert.Equal(3, System.Text.RegularExpressions.Regex.Matches(html, "type=\"radio\"").Count);
        Assert.DoesNotContain("type=\"password\"", html);
        Assert.Contains("temporary password", html);
    }

    [Fact]
    public void Edit_keeps_the_username_read_only_and_checks_the_current_role()
    {
        var html = Render<AccountFormDialog>(new()
        {
            ["Open"] = true, ["IsEdit"] = true, ["Username"] = "teacher.sample", ["DisplayName"] = "Sample Teacher", ["Role"] = RoleChoice.TeacherAndAdministrator,
        });

        Assert.Contains("Edit account", html);
        Assert.Contains("Save changes", html);
        Assert.Matches("id=\"account-username\"[^>]*readonly", html);
        Assert.Matches("type=\"radio\"[^>]*checked[^>]*>\\s*<span class=\"form-check-label\">Teacher and Administrator", html);
    }

    [Fact]
    public void Editing_your_own_account_locks_the_roles_and_says_why()
    {
        var html = Render<AccountFormDialog>(new() { ["Open"] = true, ["IsEdit"] = true, ["RolesLocked"] = true, ["Role"] = RoleChoice.TeacherAndAdministrator });

        Assert.Equal(3, System.Text.RegularExpressions.Regex.Matches(html, "type=\"radio\"[^>]*disabled").Count);
        Assert.Contains("Ask another administrator", html);
    }

    [Fact]
    public void A_refusal_is_shown_inside_the_dialog_as_an_alert()
    {
        var html = Render<AccountFormDialog>(new() { ["Open"] = true, ["Error"] = "That username is already used by another account." });

        Assert.Contains("alert alert-danger", html);
        Assert.Contains("That username is already used by another account.", html);
    }

    [Fact]
    public void While_busy_the_submit_button_cannot_be_pressed_twice()
    {
        var html = Render<AccountFormDialog>(new() { ["Open"] = true, ["Busy"] = true });

        Assert.Matches("btn-loading[^>]*disabled|disabled[^>]*btn-loading", html);
    }

    // ---- confirm dialogs --------------------------------------------------------------------------

    [Fact]
    public void Reset_confirm_names_the_person_and_says_the_old_password_stops_working()
    {
        var html = Render<AccountConfirmDialog>(new() { ["Open"] = true, ["Kind"] = AccountDialog.ConfirmReset, ["Target"] = Row(2, "Sample Student 02", "2026-00002", locked: true) });

        Assert.Contains("Reset password?", html);
        Assert.Contains("Sample Student 02", html);
        Assert.Contains("old password stops working", html);
        Assert.Contains("unlocks", html);
    }

    [Fact]
    public void Deactivate_confirm_is_a_danger_button_and_says_records_are_kept()
    {
        var html = Render<AccountConfirmDialog>(new() { ["Open"] = true, ["Kind"] = AccountDialog.ConfirmDeactivate, ["Target"] = Row(2, "Sample Student 02", "2026-00002") });

        Assert.Contains("Deactivate this account?", html);
        Assert.Contains("btn btn-danger", html);
        Assert.Contains("records are kept", html);
    }

    [Fact]
    public void Reactivate_confirm_is_a_primary_button()
    {
        var html = Render<AccountConfirmDialog>(new() { ["Open"] = true, ["Kind"] = AccountDialog.ConfirmReactivate, ["Target"] = Row(4, "Sample Student 04", "2026-00004", status: UserStatus.Deactivated) });

        Assert.Contains("Reactivate this account?", html);
        Assert.Contains("btn btn-primary", html);
    }

    // ---- temporary password dialog ----------------------------------------------------------------

    [Fact]
    public void The_temporary_password_is_in_one_read_only_box_and_the_dialog_says_it_is_shown_once()
    {
        var html = Render<TemporaryPasswordDialog>(new() { ["Open"] = true, ["Password"] = "Comet-7215-Qxzk", ["For"] = "2026-00002", ["IsReset"] = true });

        Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, "Comet-7215-Qxzk"));
        Assert.Matches("class=\"form-control font-monospace[^\"]*\"[^>]*readonly|readonly[^>]*class=\"form-control font-monospace", html);
        Assert.Contains("Password reset", html);
        Assert.Contains("only this once", html);
        Assert.Contains("Done", html);
    }

    [Fact]
    public void After_a_create_the_title_is_Account_created_and_the_person_must_change_it()
    {
        var html = Render<TemporaryPasswordDialog>(new() { ["Open"] = true, ["Password"] = "Comet-7215-Qxzk", ["For"] = "2026-00005", ["IsReset"] = false });

        Assert.Contains("Account created", html);
        Assert.Contains("must choose a new password", html);
    }
}
