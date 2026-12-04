using AdAstra.Application.Accounts;
using AdAstra.UI.Components.Account;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace AdAstra.UnitTests.Components;

/// <summary>
/// P04-UI-02b: details of the first-run screen that a screenshot compare cannot see: the rule checklist follows the typed
/// password (and uses PasswordPolicy, so it cannot disagree with the service), both password fields are masked and new-password
/// fields, the message is shown as an alert, and the page never shows a typed password as text.
/// </summary>
[Trait("Category", "Fast")]
public sealed class FirstRunRenderTests
{
    private static string Render(Dictionary<string, object?> parameters)
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        return renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<FirstRunPanel>(ParameterView.FromDictionary(parameters))).ToHtmlString()).GetAwaiter().GetResult();
    }

    private static int Met(string html) => System.Text.RegularExpressions.Regex.Matches(html, "data-met=\"true\"").Count;

    [Fact]
    public void An_empty_form_has_five_unmet_rules_no_alert_and_the_right_title()
    {
        var html = Render(new() { ["Password"] = "" });

        Assert.Equal(0, Met(html));
        Assert.Equal(5, System.Text.RegularExpressions.Regex.Matches(html, "data-rule=").Count);
        Assert.DoesNotContain("alert", html);
        Assert.Contains("Create the administrator account", html);
        Assert.Contains("Create account and sign in", html);
    }

    [Fact]
    public void A_password_meeting_every_rule_ticks_all_five()
    {
        Assert.Equal(5, Met(Render(new() { ["Password"] = "Start-2026a" })));
    }

    [Fact]
    public void Each_rule_is_ticked_by_its_own_character_kind()
    {
        // "abc": lowercase only. "ABC1": uppercase and digit. "abcdefgh!": length, lowercase, special.
        var onlyLower = Render(new() { ["Password"] = "abc" });
        Assert.Contains("data-rule=\"NoLowercase\" data-met=\"true\"", onlyLower);
        Assert.Contains("data-rule=\"NoUppercase\" data-met=\"false\"", onlyLower);
        Assert.Contains("data-rule=\"TooShort\" data-met=\"false\"", onlyLower);

        var upperDigit = Render(new() { ["Password"] = "ABC1" });
        Assert.Contains("data-rule=\"NoUppercase\" data-met=\"true\"", upperDigit);
        Assert.Contains("data-rule=\"NoDigit\" data-met=\"true\"", upperDigit);
        Assert.Contains("data-rule=\"NoSpecialCharacter\" data-met=\"false\"", upperDigit);

        var long8 = Render(new() { ["Password"] = "abcdefgh!" });
        Assert.Contains("data-rule=\"TooShort\" data-met=\"true\"", long8);
        Assert.Contains("data-rule=\"NoSpecialCharacter\" data-met=\"true\"", long8);
    }

    [Fact]
    public void A_message_is_shown_as_an_alert()
    {
        var html = Render(new() { ["Message"] = FirstRunViewModel.MismatchMessage });

        Assert.Contains("alert-danger", html);
        Assert.Contains(System.Net.WebUtility.HtmlEncode(FirstRunViewModel.MismatchMessage), html);
    }

    [Fact]
    public void Both_password_fields_are_masked_new_password_fields_and_the_form_submits_with_Enter()
    {
        var html = Render(new() { ["Password"] = "", ["ConfirmPassword"] = "" });

        Assert.Contains("id=\"first-run-password\" type=\"password\"", html);
        Assert.Contains("id=\"first-run-confirm\" type=\"password\"", html);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(html, "autocomplete=\"new-password\"").Count);
        Assert.Contains("type=\"submit\"", html);
        Assert.Contains("<form", html);
    }

    [Fact]
    public void A_typed_password_is_never_written_as_text_outside_its_input_value()
    {
        var html = Render(new() { ["Password"] = "Start-2026a", ["ConfirmPassword"] = "Start-2026a" });

        // The only places the text may appear are the two input values (type=password, so the screen shows dots).
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(html, "Start-2026a").Count);
        Assert.DoesNotContain(">Start-2026a<", html);
    }
}
