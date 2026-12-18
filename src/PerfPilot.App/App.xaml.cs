using System.Windows;
using System.Windows.Threading;
using PerfPilot.App.Services;
using PerfPilot.App.ViewModels;

namespace PerfPilot.App;

public partial class App : Application
{
    private AppServices? _services;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandledException;

        _services = new AppServices();

        // Session de Mode Gaming interrompue (plantage, arrêt brutal) : on restaure les paramètres.
        if (_services.GameMode.IsActive && _services.GameMode.HasTrackedGameExited())
        {
            _services.GameMode.Deactivate();
        }

        var main = new MainWindow { DataContext = new MainViewModel(_services) };
        MainWindow = main;
        main.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // Ne jamais laisser des paramètres modifiés derrière soi.
        if (_services?.GameMode.IsActive == true)
        {
            _services.GameMode.Deactivate();
        }

        _services?.Dispose();
        base.OnExit(e);
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _services?.History.Add("error", e.Exception.GetType().Name + ": " + e.Exception.Message, false);
        MessageBox.Show(e.Exception.Message, "PerfPilot", MessageBoxButton.OK, MessageBoxImage.Warning);
        e.Handled = true;
    }
}
