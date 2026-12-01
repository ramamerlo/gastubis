using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Gastubis;

public partial class MainWindow : Window
{
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    public MainWindow(IServiceProvider serviceProvider)
    {
        Resources.Add("services", serviceProvider);
        InitializeComponent();

        SourceInitialized += (_, _) => EnableDarkTitleBar();
        blazorWebView.BlazorWebViewInitialized += (_, e) =>
        {
            e.WebView.DefaultBackgroundColor = System.Drawing.Color.FromArgb(255, 15, 23, 42);
        };
    }

    private void EnableDarkTitleBar()
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                int useDark = 1;
                _ = DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref useDark, sizeof(int));
            }
        }
        catch
        {
            // Ignore on older Windows versions that don't support dark title bar attribute
        }
    }
}
