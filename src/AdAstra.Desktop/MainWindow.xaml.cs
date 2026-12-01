using AdAstra.Application;
using Microsoft.Extensions.DependencyInjection;

namespace AdAstra.Desktop;

public partial class MainWindow : System.Windows.Window
{
    // Injected into every page before its own scripts run: no animation, no transition, no blinking caret,
    // so two screenshots of the same screen are identical (P02-08).
    private const string NoAnimationsScript = """
        const s = document.createElement('style');
        s.textContent = '*,*::before,*::after{animation:none!important;transition:none!important;caret-color:transparent!important;scroll-behavior:auto!important}';
        document.addEventListener('DOMContentLoaded', () => document.head.appendChild(s));
        """;

    public MainWindow(IServiceProvider services)
    {
        InitializeComponent();
        WebView.Services = services;               // the WebView resolves Blazor services from the app's container

        var visualTest = services.GetRequiredService<VisualTestMode>();
        if (visualTest.Enabled)
        {
            // The outer window is fixed so it cannot drift. The exact 1366×768 page viewport that screenshots use is set by
            // Playwright's viewport emulation over CDP (spike finding), not by this frame size.
            SizeToContent = System.Windows.SizeToContent.Manual;
            ResizeMode = System.Windows.ResizeMode.NoResize;
            Width = visualTest.Width;
            Height = visualTest.Height;
            WebView.BlazorWebViewInitialized += async (_, args) =>
                await args.WebView.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(NoAnimationsScript);
        }
    }
}
