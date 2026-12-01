using AdAstra.Application;
using AdAstra.Application.Settings;
using AdAstra.Infrastructure.Database;
using AdAstra.Infrastructure.Logging;
using AdAstra.Infrastructure.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AdAstra.Desktop;

// Written as System.Windows.Application on purpose: inside the AdAstra.* namespaces the bare name
// "Application" means our own AdAstra.Application layer (MASTER-PLAN §8), not WPF's Application class.
public partial class App : System.Windows.Application
{
    /// <summary>The composition root: every service the app uses is registered here (dependency injection).</summary>
    public IServiceProvider Services { get; private set; } = null!;

    protected override void OnExit(System.Windows.ExitEventArgs e)
    {
        Services.GetRequiredService<ILogger<App>>().LogInformation("Ad Astra exiting with code {ExitCode}", e.ApplicationExitCode);
        (Services as IDisposable)?.Dispose();           // flushes the log file
        base.OnExit(e);
    }

    protected override void OnStartup(System.Windows.StartupEventArgs e)
    {
        base.OnStartup(e);

        var paths = AppPaths.ForCurrentUser();
        var settingsStore = new JsonSettingsStore(paths.SettingsFile);
        var settings = settingsStore.Load();            // never throws: a broken file gives defaults and a problem text

        var services = new ServiceCollection();
        services.AddSingleton(paths);
        services.AddSingleton<ISettingsStore>(settingsStore);
        services.AddSingleton(settings.Settings);
        services.AddAdAstraLogging(paths.LogFolder);
        services.AddWpfBlazorWebView();                 // what the BlazorWebView control needs to run
        Services = services.BuildServiceProvider();

        var log = Services.GetRequiredService<ILogger<App>>();
        log.LogInformation("Ad Astra starting. Data folder: {DataFolder}", paths.DataFolder);
        if (settings.Problem is not null) log.LogWarning("{Problem}", settings.Problem);

        var database = new DatabaseInitializer(paths.DatabaseFile, Services.GetRequiredService<ILogger<DatabaseInitializer>>()).Initialize();
        if (!database.Success)
        {
            // The WebView is not up yet, so a native message box is the fallback. The error page (shared-error-page, UI-15) takes over later.
            var p = database.Problem!;
            System.Windows.MessageBox.Show($"{p.What}\n\nWhy: {p.Why}\n\nWhat to do: {p.Fix}\n\nDetails are in the log folder:\n{paths.LogFolder}",
                "Ad Astra cannot start", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        new MainWindow(Services).Show();
    }
}
