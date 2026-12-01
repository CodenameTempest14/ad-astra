using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace AdAstra.Desktop;

/// <summary>
/// D-031: the title bar stays the native Windows one (icon, "Ad Astra", system buttons, snap layouts); only its colour
/// follows the theme. Windows 10 (1809 and later) and 11 switch a window's caption to dark with one attribute.
/// If the call is not supported the bar simply stays light: nothing breaks.
/// </summary>
internal static class TitleBarTint
{
    // DWMWA_USE_IMMERSIVE_DARK_MODE is 20 on current Windows; 19 was used by early Windows 10 builds.
    private const int DwmUseImmersiveDarkMode = 20;
    private const int DwmUseImmersiveDarkModeBefore20H1 = 19;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    public static void Apply(System.Windows.Window window, bool dark)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return;           // the native window does not exist yet; call again from SourceInitialized
        var value = dark ? 1 : 0;
        if (DwmSetWindowAttribute(handle, DwmUseImmersiveDarkMode, ref value, sizeof(int)) != 0)
            DwmSetWindowAttribute(handle, DwmUseImmersiveDarkModeBefore20H1, ref value, sizeof(int));
    }
}
