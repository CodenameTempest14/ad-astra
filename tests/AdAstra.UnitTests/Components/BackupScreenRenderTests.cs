using AdAstra.Application;
using AdAstra.Application.Backup;
using AdAstra.UI.Components.Backup;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using Xunit;

namespace AdAstra.UnitTests.Components;

/// <summary>
/// P04-UI-04: what a screenshot compare cannot see about the backup screen. Each test fails if a component stops saying
/// the thing: the type shown as a word, one Restore button per row, a restore dialog that names the file and keeps its
/// red button disabled until the word is typed, a refusal shown with what / why / fix, closed dialogs drawing nothing.
/// </summary>
[Trait("Category", "Fast")]
public sealed class BackupScreenRenderTests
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

    private static readonly DateTime Now = new(2026, 12, 4, 10, 0, 0, DateTimeKind.Utc);

    private static BackupRow Row(string name, BackupKind kind = BackupKind.Backup, long size = 2048) =>
        new(new BackupFile(@"C:\Sample\backups\" + name, new DateTime(2026, 12, 4, 7, 30, 0, DateTimeKind.Utc), size), kind);

    // ---- history table ----------------------------------------------------------------------------

    [Fact]
    public void Each_file_is_a_row_with_its_name_a_type_word_the_time_the_size_and_its_own_Restore_button()
    {
        var html = Render<BackupListTable>(new()
        {
            ["Rows"] = new List<BackupRow> { Row("adastra-20261204T073000Z.db", size: 1536), Row("adastra-20261203T081500Z-before-restore.db", BackupKind.SafetyCopy) },
            ["NowUtc"] = Now,
            ["Zone"] = TimeZoneInfo.Utc,
        });

        Assert.Contains("data-backup=\"adastra-20261204T073000Z.db\"", html);
        Assert.Contains("data-backup=\"adastra-20261203T081500Z-before-restore.db\"", html);
        Assert.Contains(">Backup</span>", html);
        Assert.Contains(">Safety copy</span>", html);
        Assert.Contains("Today, 07:30", html);
        Assert.Contains("1.5 KB", html);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(html, "data-action=\"restore\"").Count);
    }

    [Fact]
    public void The_safety_copy_badge_is_only_on_before_restore_files()
    {
        var html = Render<BackupListTable>(new() { ["Rows"] = new List<BackupRow> { Row("adastra-20261204T073000Z.db") }, ["NowUtc"] = Now, ["Zone"] = TimeZoneInfo.Utc });

        Assert.DoesNotContain("Safety copy", html);
    }

    // ---- restore dialog ---------------------------------------------------------------------------

    private static Dictionary<string, object?> Dialog(bool unlocked = false, bool open = true, UserFacingProblem? problem = null, string? error = null) => new()
    {
        ["Open"] = open,
        ["Target"] = Row("adastra-20261203T070000Z.db", size: 1_265_664),
        ["ConfirmText"] = unlocked ? "RESTORE" : "",
        ["Unlocked"] = unlocked,
        ["Problem"] = problem,
        ["Error"] = error,
        ["NowUtc"] = Now,
        ["Zone"] = TimeZoneInfo.Utc,
    };

    [Fact]
    public void The_restore_dialog_names_the_file_warns_what_is_replaced_and_asks_for_the_word()
    {
        var html = Render<RestoreConfirmDialog>(Dialog());

        Assert.Contains("Restore this backup?", html);
        Assert.Contains("adastra-20261203T070000Z.db", html);
        Assert.Contains("This replaces everything in Ad Astra", html);
        Assert.Contains("safety copy", html);
        Assert.Contains("signs you out", html);
        Assert.Contains("Type RESTORE to confirm", html);
        Assert.Contains("id=\"restore-confirm\"", html);
    }

    [Fact]
    public void The_red_Restore_button_is_disabled_until_the_word_is_typed()
    {
        var locked = Render<RestoreConfirmDialog>(Dialog(unlocked: false));
        var unlocked = Render<RestoreConfirmDialog>(Dialog(unlocked: true));

        Assert.Matches("<button[^>]*id=\"restore-submit\"[^>]*disabled|<button[^>]*disabled[^>]*id=\"restore-submit\"", locked);
        Assert.DoesNotMatch("<button[^>]*id=\"restore-submit\"[^>]*disabled|<button[^>]*disabled[^>]*id=\"restore-submit\"", unlocked);
        Assert.Matches("<button[^>]*btn-danger[^>]*>|<button[^>]*id=\"restore-submit\"", unlocked);
    }

    [Fact]
    public void A_refusal_shows_what_why_and_fix_inside_the_dialog()
    {
        var html = Render<RestoreConfirmDialog>(Dialog(problem: new UserFacingProblem("That backup cannot be restored.", "The file is damaged.", "Choose another backup.")));

        Assert.Contains("id=\"restore-problem\"", html);
        Assert.Contains("That backup cannot be restored.", html);
        Assert.Contains("The file is damaged.", html);
        Assert.Contains("Choose another backup.", html);
    }

    [Fact]
    public void A_plain_error_shows_as_an_alert_and_no_problem_box_is_drawn_without_one()
    {
        var withError = Render<RestoreConfirmDialog>(Dialog(error: "Type RESTORE to confirm."));
        var plain = Render<RestoreConfirmDialog>(Dialog());

        Assert.Contains("id=\"restore-error\"", withError);
        Assert.DoesNotContain("id=\"restore-problem\"", plain);
        Assert.DoesNotContain("id=\"restore-error\"", plain);
    }

    [Fact]
    public void A_closed_restore_dialog_draws_nothing()
    {
        var html = Render<RestoreConfirmDialog>(Dialog(open: false));

        Assert.DoesNotContain("Restore this backup?", html);
        Assert.DoesNotContain("restore-confirm", html);
    }
}
