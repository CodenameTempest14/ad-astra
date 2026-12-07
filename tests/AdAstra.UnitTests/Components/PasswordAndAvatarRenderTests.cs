using AdAstra.UI.Components.Avatar;
using AdAstra.UI.Components.Forms;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace AdAstra.UnitTests.Components;

/// <summary>
/// Renders the P04-UI-01 components to HTML and checks the details a screenshot compare cannot see: the Playwright limit is
/// 0.5 % of the page, and a mutation that drew square avatars round moved only 0.06 % (s44), so it would pass as "Match".
/// </summary>
[Trait("Category", "Fast")]
public sealed class PasswordAndAvatarRenderTests
{
    private static string Render<T>(Dictionary<string, object?> parameters) where T : IComponent
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        return renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<T>(ParameterView.FromDictionary(parameters))).ToHtmlString()).GetAwaiter().GetResult();
    }

    [Fact]
    public void Avatar_square_uses_the_square_class_and_not_the_round_one()
    {
        var html = Render<AppAvatar>(new() { ["Name"] = "Ada Lovelace", ["Shape"] = "square" });
        Assert.Contains("avatar-square", html);
        Assert.DoesNotContain("avatar-rounded", html);
        Assert.Contains(">AL<", html);
    }

    [Fact]
    public void Avatar_default_is_round_and_a_size_adds_its_class()
    {
        var html = Render<AppAvatar>(new() { ["Name"] = "Ada Lovelace", ["Size"] = "xl" });
        Assert.Contains("avatar-rounded", html);
        Assert.DoesNotContain("avatar-square", html);
        Assert.Contains("avatar-xl", html);
    }

    [Fact]
    public void Avatar_without_a_name_shows_the_user_icon_and_still_has_an_accessible_name()
    {
        var html = Render<AppAvatar>(new());
        Assert.Contains("<svg", html);
        Assert.Contains("aria-label=\"User\"", html);
    }

    [Fact]
    public void Avatar_status_dot_is_drawn_with_its_colour_and_the_title_carries_the_meaning()
    {
        var html = Render<AppAvatar>(new() { ["Name"] = "Ada Lovelace", ["Status"] = "danger", ["Title"] = "Ada Lovelace (locked)" });
        Assert.Contains("badge bg-danger", html);
        Assert.Contains("aria-label=\"Ada Lovelace (locked)\"", html);
    }

    [Fact]
    public void Password_field_starts_hidden_with_a_show_button()
    {
        var html = Render<PasswordField>(new() { ["Label"] = "Password", ["Value"] = "Abcdef1!" });
        Assert.Contains("type=\"password\"", html);
        Assert.Contains("aria-label=\"Show password\"", html);
        Assert.Contains("aria-pressed=\"false\"", html);
    }

    [Theory]
    [InlineData("abc", "weak", 1)]
    [InlineData("Abcdefgh", "fair", 2)]
    [InlineData("Abcdefg1", "good", 3)]
    [InlineData("Abcdef1!", "strong", 4)]
    public void Password_field_fills_as_many_segments_as_the_rating(string password, string level, int segments)
    {
        var html = Render<PasswordField>(new() { ["Value"] = password, ["ShowStrength"] = true });
        Assert.Equal(segments, CountOf(html, "strength-segment active"));
        Assert.Equal(4, CountOf(html, "strength-segment"));
        Assert.Contains($"data-bs-strength=\"{level}\"", html);
    }

    [Fact]
    public void Password_field_shows_the_rules_hint_only_while_empty()
    {
        Assert.Contains("the rules", Render<PasswordField>(new() { ["ShowStrength"] = true, ["Hint"] = "the rules" }));
        Assert.DoesNotContain("the rules", Render<PasswordField>(new() { ["ShowStrength"] = true, ["Hint"] = "the rules", ["Value"] = "a" }));
    }

    [Fact]
    public void Password_field_without_ShowStrength_draws_no_bar()
        => Assert.DoesNotContain("strength", Render<PasswordField>(new() { ["Value"] = "Abcdef1!" }));

    [Fact]
    public void Password_field_appears_exactly_once_in_the_markup_as_the_input_value()
    {
        const string secret = "Zq9!SecretValue";
        var html = Render<PasswordField>(new() { ["Value"] = secret, ["ShowStrength"] = true, ["Label"] = "Password" });
        Assert.Equal(1, CountOf(html, secret));
    }

    private static int CountOf(string text, string part)
    {
        var n = 0;
        for (var i = text.IndexOf(part, StringComparison.Ordinal); i >= 0; i = text.IndexOf(part, i + part.Length, StringComparison.Ordinal)) n++;
        return n;
    }

    [Fact]
    public void An_invalid_password_field_carries_the_is_invalid_class_so_the_red_border_and_icon_are_drawn()
    {
        var html = Render<PasswordField>(new() { ["Id"] = "p", ["Invalid"] = true });
        Assert.Contains("aria-invalid=\"true\"", html);
        Assert.Contains("form-control is-invalid", html);
    }

    [Fact]
    public void A_valid_password_field_has_neither_the_class_nor_the_attribute()
    {
        var html = Render<PasswordField>(new() { ["Id"] = "p" });
        Assert.DoesNotContain("is-invalid", html);
        Assert.DoesNotContain("aria-invalid", html);
    }
}
