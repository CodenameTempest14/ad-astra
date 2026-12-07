using AdAstra.UI.Components.Shell;
using Xunit;

namespace AdAstra.UnitTests.Shell;

[Trait("Category", "Fast")]
public sealed class NavCatalogTests
{
    [Fact]
    public void Teacher_sees_the_teaching_and_results_rows_in_that_order()
    {
        var rows = NavCatalog.For(ShellRole.Teacher);

        Assert.Equal(
            new[] { "Dashboard", "Assessments", "Question bank", "Gradebook", "Clarifications" },
            rows.Select(r => r.Title));
        Assert.Equal(new[] { "Teaching", "Teaching", "Teaching", "Results", "Results" }, rows.Select(r => r.Section));
    }

    [Fact]
    public void Every_row_has_a_distinct_route()
    {
        var hrefs = NavCatalog.For(ShellRole.Teacher).Select(r => r.Href).ToList();

        Assert.Equal(hrefs.Count, hrefs.Distinct().Count());
    }

    [Theory]
    [InlineData("", "Dashboard")]
    [InlineData("/", "Dashboard")]
    [InlineData("assessments", "Assessments")]
    [InlineData("assessments/", "Assessments")]
    [InlineData("assessments?tab=2", "Assessments")]
    [InlineData("assessments#top", "Assessments")]
    [InlineData("gradebook", "Gradebook")]
    public void Finds_the_row_for_a_route_whatever_the_slashes_or_query(string relativePath, string expectedTitle)
    {
        var row = NavCatalog.Find(NavCatalog.For(ShellRole.Teacher), relativePath);

        Assert.NotNull(row);
        Assert.Equal(expectedTitle, row.Title);
    }

    [Fact]
    public void An_unknown_route_has_no_row_so_nothing_is_highlighted()
    {
        Assert.Null(NavCatalog.Find(NavCatalog.For(ShellRole.Teacher), "no-such-page"));
    }

    [Fact]
    public void Only_the_exact_route_matches_not_a_longer_one_that_starts_the_same()
    {
        Assert.Null(NavCatalog.Find(NavCatalog.For(ShellRole.Teacher), "assessments-archive"));
    }

    [Fact]
    public void Route_matching_ignores_letter_case()
    {
        var row = NavCatalog.Find(NavCatalog.For(ShellRole.Teacher), "Question-Bank");

        Assert.Equal("Question bank", row?.Title);
    }

    [Fact]
    public void A_page_without_a_sidebar_row_still_has_a_breadcrumb_title()
    {
        var page = NavCatalog.FindPage(NavCatalog.For(ShellRole.Teacher), "toolchains");

        Assert.NotNull(page);
        Assert.Equal(("System", "Toolchains"), (page.Section, page.Title));
        Assert.DoesNotContain(page, NavCatalog.For(ShellRole.Teacher));   // so no sidebar row lights up
    }

    [Fact]
    public void FindPage_prefers_the_sidebar_row_and_returns_null_for_an_unknown_route()
    {
        var rows = NavCatalog.For(ShellRole.Teacher);

        Assert.Equal("Gradebook", NavCatalog.FindPage(rows, "gradebook")!.Title);
        Assert.Null(NavCatalog.FindPage(rows, "no-such-page"));
    }

    [Fact]
    public void Administrator_sees_every_teacher_row_plus_the_Administration_rows()
    {
        var teacher = NavCatalog.For(ShellRole.Teacher);
        var admin = NavCatalog.For(ShellRole.Administrator);

        Assert.Equal(teacher, admin.Take(teacher.Count));
        Assert.Equal(
            [("Administration", "Accounts", "accounts"), ("Administration", "Academic structure", "academic"), ("Administration", "Backup and restore", "backup"), ("Administration", "Settings", "settings")],
            admin.Skip(teacher.Count).Select(r => (r.Section, r.Title, r.Href)));
    }

    [Fact]
    public void A_teacher_has_no_Accounts_row_and_the_Accounts_route_has_no_teacher_highlight()
    {
        Assert.DoesNotContain(NavCatalog.For(ShellRole.Teacher), r => r.Title == "Accounts");
        Assert.Null(NavCatalog.Find(NavCatalog.For(ShellRole.Teacher), "accounts"));
        Assert.DoesNotContain(NavCatalog.For(ShellRole.Teacher), r => r.Href == "backup");
        Assert.DoesNotContain(NavCatalog.For(ShellRole.Teacher), r => r.Href == "academic");
    }

    [Theory]
    [InlineData("Administrator", ShellRole.Administrator)]
    [InlineData("Teacher", ShellRole.Teacher)]
    [InlineData("Student", ShellRole.Teacher)]
    public void The_shell_role_follows_the_highest_role_the_account_holds(string label, ShellRole expected)
    {
        var roles = label switch
        {
            "Administrator" => new HashSet<AdAstra.Domain.Role> { AdAstra.Domain.Role.Teacher, AdAstra.Domain.Role.Administrator },
            "Teacher" => new HashSet<AdAstra.Domain.Role> { AdAstra.Domain.Role.Teacher },
            _ => new HashSet<AdAstra.Domain.Role> { AdAstra.Domain.Role.Student },
        };

        Assert.Equal(expected, NavCatalog.RoleFor(roles));
    }
}
