using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using PerfPilot.App.ViewModels;

namespace PerfPilot.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => EnableDarkTitleBar();
        StateChanged += (_, _) => (DataContext as MainViewModel)?.SetWindowVisible(WindowState != WindowState.Minimized);
    }

    /// <summary>Barre de titre sombre (Windows 10 20H1+ et Windows 11).</summary>
    private void EnableDarkTitleBar()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        int enabled = 1;
        if (DwmSetWindowAttribute(hwnd, 20, ref enabled, sizeof(int)) != 0)
        {
            DwmSetWindowAttribute(hwnd, 19, ref enabled, sizeof(int));
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
