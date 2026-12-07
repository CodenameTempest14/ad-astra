using AdAstra.UI.Components.Forms;
using AdAstra.UI.Components.Tabs;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace AdAstra.UnitTests.Components;

/// <summary>
/// Renders the P05-UI-01 components and checks what a screenshot compare cannot see: which choice the screen reader hears as
/// chosen, which one is in the Tab order, and that a number input's button is off at its bound.
/// </summary>
[Trait("Category", "Fast")]
public sealed class TabsSegmentedNumberRenderTests
{
    private enum Mode { Practice, Assignment, Exam }

    private static string Render<T>(Dictionary<string, object?> parameters) where T : IComponent
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        return renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<T>(ParameterView.FromDictionary(parameters))).ToHtmlString()).GetAwaiter().GetResult();
    }

    private static readonly TabItem[] QuestionTabs =
    [
        new("statement", "Statement"), new("starter", "Starter code"), new("tests", "Test cases", Count: 4),
        new("scoring", "Scoring", Disabled: true),
    ];

    private static string Tag(string html, string marker)
    {
        var at = html.IndexOf(marker, StringComparison.Ordinal);
        Assert.True(at >= 0, $"'{marker}' not found");
        var start = html.LastIndexOf('<', at);
        return html[start..(html.IndexOf('>', at) + 1)];
    }

    [Fact]
    public void Tabs_mark_the_active_tab_selected_and_only_it_in_the_tab_order()
    {
        var html = Render<AppTabs>(new() { ["Items"] = QuestionTabs, ["Active"] = "tests", ["Id"] = "q", ["Label"] = "Question parts" });
        var tests = Tag(html, "data-tab=\"tests\"");
        var statement = Tag(html, "data-tab=\"statement\"");
        Assert.Contains("aria-selected=\"true\"", tests);
        Assert.Contains("tabindex=\"0\"", tests);
        Assert.Contains("nav-link active", tests);
        Assert.Contains("aria-selected=\"false\"", statement);
        Assert.Contains("tabindex=\"-1\"", statement);
        Assert.Contains("role=\"tablist\" aria-label=\"Question parts\"", html);
        Assert.Contains("role=\"tabpanel\" id=\"q-panel\" aria-labelledby=\"q-tab-tests\"", html);
        Assert.Contains("badge bg-secondary-lt ms-2\">4<", html);
    }

    [Fact]
    public void A_disabled_tab_is_off_and_never_the_active_one()
    {
        var html = Render<AppTabs>(new() { ["Items"] = QuestionTabs, ["Active"] = "scoring", ["Id"] = "q" });
        var scoring = Tag(html, "data-tab=\"scoring\"");
        Assert.Contains("disabled", scoring);
        Assert.Contains("aria-selected=\"false\"", scoring);
        Assert.Contains("aria-selected=\"true\"", Tag(html, "data-tab=\"statement\"")); // falls back to the first enabled tab
    }

    private static readonly SegmentOption<Mode>[] Modes =
    [
        new(Mode.Practice, "Practice"), new(Mode.Assignment, "Assignment"), new(Mode.Exam, "Exam", Disabled: true),
    ];

    [Fact]
    public void Segmented_control_is_a_radio_group_with_the_chosen_value_checked_and_tabbable()
    {
        var html = Render<SegmentedControl<Mode>>(new() { ["Options"] = Modes, ["Value"] = Mode.Assignment, ["Label"] = "Mode", ["Id"] = "m" });
        Assert.Contains("role=\"radiogroup\" id=\"m\" aria-labelledby=\"m-label\"", html);
        Assert.Contains("id=\"m-label\">Mode<", html);
        var assignment = Tag(html, "data-value=\"Assignment\"");
        Assert.Contains("aria-checked=\"true\"", assignment);
        Assert.Contains("tabindex=\"0\"", assignment);
        var practice = Tag(html, "data-value=\"Practice\"");
        Assert.Contains("aria-checked=\"false\"", practice);
        Assert.Contains("tabindex=\"-1\"", practice);
        Assert.Contains("disabled", Tag(html, "data-value=\"Exam\""));
        Assert.DoesNotContain("tablist", html);
    }

    [Fact]
    public void Segmented_control_with_nothing_chosen_still_has_one_tab_stop()
    {
        var html = Render<SegmentedControl<Mode?>>(new()
        {
            ["Options"] = new SegmentOption<Mode?>[] { new(Mode.Practice, "Practice"), new(Mode.Exam, "Exam") }, ["AriaLabel"] = "Mode",
        });
        Assert.Contains("tabindex=\"0\"", Tag(html, "data-value=\"Practice\""));
        Assert.DoesNotContain("aria-checked=\"true\"", html);
        Assert.Contains("aria-label=\"Mode\"", html);
    }

    [Fact]
    public void A_disabled_segmented_control_turns_every_choice_off()
    {
        var html = Render<SegmentedControl<Mode>>(new() { ["Options"] = Modes, ["Value"] = Mode.Practice, ["Disabled"] = true, ["AriaLabel"] = "Mode" });
        Assert.Contains("disabled", Tag(html, "data-value=\"Practice\""));
        Assert.Contains("disabled", Tag(html, "data-value=\"Assignment\""));
        Assert.DoesNotContain("tabindex=\"0\"", html);
    }

    [Fact]
    public void Number_input_at_its_minimum_has_the_decrease_button_off_and_the_increase_on()
    {
        var html = Render<NumberInput>(new() { ["Value"] = 1m, ["Min"] = 1m, ["Max"] = 10m, ["Label"] = "Attempts", ["Id"] = "att" });
        Assert.Contains("disabled", Tag(html, "data-bs-number-input-action=\"decrement\""));
        Assert.DoesNotContain("disabled", Tag(html, "data-bs-number-input-action=\"increment\""));
        Assert.Contains("aria-label=\"Decrease Attempts\"", html);
        Assert.Contains("for=\"att\"", html);
        var input = Tag(html, "role=\"spinbutton\"");
        Assert.Contains("value=\"1\"", input);
        Assert.Contains("aria-valuemin=\"1\"", input);
        Assert.Contains("aria-valuemax=\"10\"", input);
        Assert.Contains("aria-valuenow=\"1\"", input);
        Assert.Contains("inputmode=\"numeric\"", input);
    }

    [Fact]
    public void Number_input_at_its_maximum_has_the_increase_button_off()
    {
        var html = Render<NumberInput>(new() { ["Value"] = 10m, ["Min"] = 1m, ["Max"] = 10m, ["AriaLabel"] = "Attempts" });
        Assert.Contains("disabled", Tag(html, "data-bs-number-input-action=\"increment\""));
        Assert.DoesNotContain("disabled", Tag(html, "data-bs-number-input-action=\"decrement\""));
    }

    [Fact]
    public void Number_input_shows_the_step_decimals_and_keeps_a_value_from_outside_inside_the_bounds()
    {
        var html = Render<NumberInput>(new() { ["Value"] = 1.5m, ["Step"] = 0.25m, ["Min"] = 0m, ["Max"] = 10m, ["AriaLabel"] = "Hours" });
        Assert.Contains("value=\"1.50\"", html);
        Assert.Contains("inputmode=\"decimal\"", html);
        var clamped = Render<NumberInput>(new() { ["Value"] = 5000m, ["Max"] = 1000m, ["AriaLabel"] = "Weight" });
        Assert.Contains("value=\"1000\"", clamped);
    }

    [Fact]
    public void Read_only_and_disabled_number_inputs_turn_both_buttons_off()
    {
        foreach (var flag in new[] { "ReadOnly", "Disabled" })
        {
            var html = Render<NumberInput>(new() { ["Value"] = 3m, [flag] = true, ["AriaLabel"] = "Seats" });
            Assert.Contains("disabled", Tag(html, "data-bs-number-input-action=\"decrement\""));
            Assert.Contains("disabled", Tag(html, "data-bs-number-input-action=\"increment\""));
        }
    }

    [Fact]
    public void Invalid_number_input_marks_the_field_and_shows_the_message()
    {
        var html = Render<NumberInput>(new() { ["Value"] = 0m, ["Invalid"] = true, ["Feedback"] = "Points must be more than 0.", ["Label"] = "Points" });
        var input = Tag(html, "role=\"spinbutton\"");
        Assert.Contains("is-invalid", input);
        Assert.Contains("aria-invalid=\"true\"", input);
        Assert.Contains("<div class=\"invalid-feedback\">Points must be more than 0.</div>", html);
    }
}
