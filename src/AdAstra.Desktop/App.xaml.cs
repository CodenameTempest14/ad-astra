using Microsoft.Extensions.DependencyInjection;

namespace AdAstra.Desktop;

// Written as System.Windows.Application on purpose: inside the AdAstra.* namespaces the bare name
// "Application" means our own AdAstra.Application layer (MASTER-PLAN §8), not WPF's Application class.
public partial class App : System.Windows.Application
{
    /// <summary>The composition root: every service the app uses is registered here (dependency injection).</summary>
    public IServiceProvider Services { get; private set; } = null!;

    protected override void OnStartup(System.Windows.StartupEventArgs e)
    {
        base.OnStartup(e);

        var services = new ServiceCollection();
        services.AddWpfBlazorWebView();           // what the BlazorWebView control needs to run
        Services = services.BuildServiceProvider();

        new MainWindow(Services).Show();
    }
}
