using AdAstra.Application.Notifications;
using Xunit;

namespace AdAstra.UnitTests.Application;

[Trait("Category", "Fast")]
public class ToastServiceTests
{
    [Fact]
    public void Show_adds_a_message_and_raises_Changed()
    {
        var service = new ToastService();
        var changes = 0;
        service.Changed += () => changes++;

        var id = service.Show(ToastKind.Success, "Saved it.");

        var message = Assert.Single(service.Messages);
        Assert.Equal(id, message.Id);
        Assert.Equal("Saved it.", message.Text);
        Assert.Equal(ToastService.DefaultLifetime, message.AutoDismissAfter);
        Assert.Equal(1, changes);
    }

    [Fact]
    public void Errors_stay_until_dismissed()
    {
        var service = new ToastService();
        service.Show(ToastKind.Error, "Could not start.");
        Assert.Null(Assert.Single(service.Messages).AutoDismissAfter);
    }

    [Fact]
    public void Dismiss_removes_only_that_message_and_ignores_unknown_ids()
    {
        var service = new ToastService();
        var first = service.Show(ToastKind.Info, "one");
        service.Show(ToastKind.Info, "two");
        var changes = 0;
        service.Changed += () => changes++;

        service.Dismiss(first);
        service.Dismiss(9999);

        Assert.Equal("two", Assert.Single(service.Messages).Text);
        Assert.Equal(1, changes);
    }

    [Fact]
    public void Keeps_at_most_MaxVisible_and_drops_the_oldest()
    {
        var service = new ToastService();
        for (var i = 1; i <= ToastService.MaxVisible + 2; i++) service.Show(ToastKind.Info, $"m{i}");

        Assert.Equal(ToastService.MaxVisible, service.Messages.Count);
        Assert.Equal("m3", service.Messages[0].Text);
    }

    [Fact]
    public void Trimming_keeps_an_unread_error_and_drops_the_oldest_non_error()
    {
        var service = new ToastService();
        service.Show(ToastKind.Error, "Could not save.");
        for (var i = 1; i <= ToastService.MaxVisible + 2; i++) service.Show(ToastKind.Info, $"m{i}");

        Assert.Equal(ToastService.MaxVisible, service.Messages.Count);
        Assert.Contains(service.Messages, m => m.Kind == ToastKind.Error && m.Text == "Could not save.");
    }

    [Fact]
    public void When_every_toast_is_an_error_the_oldest_error_still_goes_so_the_limit_holds()
    {
        var service = new ToastService();
        for (var i = 1; i <= ToastService.MaxVisible + 1; i++) service.Show(ToastKind.Error, $"e{i}");

        Assert.Equal(ToastService.MaxVisible, service.Messages.Count);
        Assert.Equal("e2", service.Messages[0].Text);
    }

    [Fact]
    public void Show_rejects_empty_text()
    {
        Assert.Throws<ArgumentException>(() => new ToastService().Show(ToastKind.Info, " "));
    }
}
