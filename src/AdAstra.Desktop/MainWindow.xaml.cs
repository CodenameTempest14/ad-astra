namespace AdAstra.Desktop;

public partial class MainWindow : System.Windows.Window
{
    public MainWindow(IServiceProvider services)
    {
        InitializeComponent();
        WebView.Services = services;               // the WebView resolves Blazor services from the app's container
    }
}
