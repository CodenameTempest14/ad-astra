using AdAstra.Application.Accounts;
using AdAstra.Domain;
using Xunit;

namespace AdAstra.UnitTests.Application;

/// <summary>
/// P04-UI-02c: where the app sends a person at start-up and on every page change. A pure rule, so each branch is a test:
/// no account at all → the first-run screen; accounts but nobody signed in → the sign-in page; signed in → the sign-in and
/// first-run pages are not shown again. The visual-test specimens and the dev pages stay open (the UI-GATE needs them).
/// Paths are relative to the app's base address, as <c>NavigationManager.ToBaseRelativePath</c> gives them.
/// </summary>
[Trait("Category", "Fast")]
public sealed class StartupGateTests
{
    [Theory]
    [InlineData("", "/first-run")]
    [InlineData("assessments", "/first-run")]
    [InlineData("login", "/first-run")]
    [InlineData("first-run", null)]
    public void With_no_account_every_page_but_first_run_goes_to_first_run(string path, string? expected)
        => Assert.Equal(expected, StartupGate.RedirectFor(path, needsFirstAdministrator: true, signedIn: false));

    [Theory]
    [InlineData("", "/login")]
    [InlineData("assessments", "/login")]
    [InlineData("toolchains", "/login")]
    [InlineData("first-run", "/login")]
    [InlineData("login", null)]
    public void With_accounts_and_nobody_signed_in_every_page_but_login_goes_to_login(string path, string? expected)
        => Assert.Equal(expected, StartupGate.RedirectFor(path, needsFirstAdministrator: false, signedIn: false));

    [Theory]
    [InlineData("", null)]
    [InlineData("assessments", null)]
    [InlineData("toolchains", null)]
    [InlineData("login", "/")]
    [InlineData("first-run", "/")]
    public void When_signed_in_the_pages_are_open_but_login_and_first_run_go_home(string path, string? expected)
        => Assert.Equal(expected, StartupGate.RedirectFor(path, needsFirstAdministrator: false, signedIn: true));

    [Theory]
    [InlineData("visual/shared-login/default", true, false)]
    [InlineData("visual/shared-login/default", false, false)]
    [InlineData("visual/button/default", false, true)]
    [InlineData("dev/components", true, false)]
    [InlineData("dev/editor", false, false)]
    public void Specimens_and_dev_pages_are_never_redirected(string path, bool needsFirst, bool signedIn)
        => Assert.Null(StartupGate.RedirectFor(path, needsFirst, signedIn));

    [Theory]
    [InlineData("login?x=1", false, false, null)]
    [InlineData("Login", false, false, null)]
    [InlineData("login/", false, false, null)]
    [InlineData("login#top", false, false, null)]
    [InlineData("/login", false, false, null)]
    [InlineData("assessments?tab=2", false, false, "/login")]
    [InlineData("Visual/x/y", false, false, null)]
    [InlineData("DEV/components", true, false, null)]
    public void A_path_is_compared_without_query_hash_case_or_slashes(string path, bool needsFirst, bool signedIn, string? expected)
        => Assert.Equal(expected, StartupGate.RedirectFor(path, needsFirst, signedIn));

    [Fact]
    public void A_page_whose_name_only_starts_like_an_open_one_is_still_gated()
    {
        Assert.Equal("/login", StartupGate.RedirectFor("devices", false, false));
        Assert.Equal("/login", StartupGate.RedirectFor("visualise", false, false));
        Assert.Equal("/login", StartupGate.RedirectFor("login-help", false, false));
    }
}
