using AdAstra.Application.Accounts;
using AdAstra.UI.Components.Account;
using AdAstra.UI.Components.Button;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace AdAstra.UnitTests.Components;

/// <summary>
/// P04-UI-02: details of the sign-in screen that a screenshot compare would let through (the 0.5 % page limit) or cannot see:
/// the button keeps its Tabler classes when the caller adds one (the first pass of s45 caught this as a plain grey button),
/// D-042 (the screen never says "locked" or "unknown user"), and the password field never shows a typed password as text.
/// </summary>
[Trait("Category", "Fast")]
public sealed class LoginRenderTests
{
    private static string Render<T>(Dictionary<string, object?> parameters) where T : IComponent
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        return renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<T>(ParameterView.FromDictionary(parameters))).ToHtmlString()).GetAwaiter().GetResult();
    }

    private static RenderFragment Text(string text) => b => b.AddContent(0, text);

    [Fact]
    public void A_class_added_to_a_button_is_added_to_its_own_classes_not_instead_of_them()
    {
        var html = Render<AppButton>(new() { ["class"] = "w-100", ["Variant"] = "primary", ["ChildContent"] = Text("Go") });

        Assert.Contains("btn btn-primary", html);
        Assert.Contains("w-100", html);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, "class=\""));   // one class attribute, not two
    }

    [Fact]
    public void The_empty_login_form_has_no_message_and_no_hint()
    {
        var html = Render<LoginPanel>(new() { ["Username"] = "", ["Password"] = "" });

        Assert.DoesNotContain("alert", html);
        Assert.DoesNotContain("Ask your teacher", html);
        Assert.Contains("Sign in to Ad Astra", html);
    }

    [Fact]
    public void An_error_shows_the_message_alone_and_the_hint_only_when_asked()
    {
        var error = Render<LoginPanel>(new() { ["Message"] = LoginViewModel.FailureMessage });
        var locked = Render<LoginPanel>(new() { ["Message"] = LoginViewModel.FailureMessage, ["ShowAskTeacherHint"] = true });

        Assert.Contains("alert-danger", error);
        Assert.Contains(System.Net.WebUtility.HtmlEncode(LoginViewModel.FailureMessage), error);
        Assert.DoesNotContain("Ask your teacher", error);
        Assert.Contains("Ask your teacher", locked);
    }

    [Fact]
    public void The_login_screen_never_says_locked_or_unknown_user_D042()
    {
        var html = Render<LoginPanel>(new() { ["Message"] = LoginViewModel.FailureMessage, ["ShowAskTeacherHint"] = true });

        Assert.DoesNotContain("locked", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("no such", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("not found", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("deactivated", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void The_password_is_a_password_input_and_the_form_submits_with_the_enter_key()
    {
        var html = Render<LoginPanel>(new() { ["Username"] = "ada.admin", ["Password"] = "" });

        Assert.Contains("id=\"login-password\" type=\"password\"", html);
        Assert.Contains("autocomplete=\"current-password\"", html);
        Assert.Contains("type=\"submit\"", html);   // a real submit button inside a <form>: Enter works
        Assert.Contains("<form", html);
    }
}
