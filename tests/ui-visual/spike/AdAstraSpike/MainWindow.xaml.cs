using Microsoft.AspNetCore.Components.WebView.Wpf;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Windows;

namespace AdAstraSpike;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        var services = new ServiceCollection();
        services.AddWpfBlazorWebView();
        // Diagnostics: write every Blazor/WebView log line to a temp file so a silent failure becomes visible.
        services.AddLogging(b => b.SetMinimumLevel(LogLevel.Trace).AddProvider(new FileLoggerProvider()));
        Resources.Add("services", services.BuildServiceProvider());
        InitializeComponent();
    }
}

internal sealed class FileLoggerProvider : ILoggerProvider
{
    private static readonly string Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "adastra-spike-blazor.log");
    public ILogger CreateLogger(string categoryName) => new FileLogger(categoryName);
    public void Dispose() { }

    private sealed class FileLogger(string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? ex, Func<TState, Exception?, string> fmt)
        {
            try { System.IO.File.AppendAllText(Path, $"{level} {category}: {fmt(state, ex)} {ex}{Environment.NewLine}"); } catch { }
        }
    }
}
