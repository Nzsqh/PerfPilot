using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PerfPilot.App.Services;
using PerfPilot.Core.Common;

namespace PerfPilot.App.ViewModels;

public sealed partial class SettingsViewModel : ViewModelBase
{
    public SettingsViewModel(AppServices services)
        : base(services)
    {
        _language = services.Settings.Language;
        _refreshInterval = services.Settings.RefreshIntervalMs;
        _createRestorePoints = services.Settings.CreateRestorePoints;
    }

    public IReadOnlyList<KeyValuePair<string, string>> Languages { get; } =
    [
        new("fr", "Français"),
        new("en", "English"),
    ];

    public IReadOnlyList<int> Intervals { get; } = [500, 1000, 2000, 5000];

    [ObservableProperty] private string _language;
    [ObservableProperty] private int _refreshInterval;
    [ObservableProperty] private bool _createRestorePoints;

    public string DataFolder => AppPaths.DataRoot;

    public string Version => typeof(SettingsViewModel).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";

    partial void OnLanguageChanged(string value)
    {
        Services.Settings.Language = value;
        Services.Settings.Save();
        Services.Localizer.SetLanguage(value);
    }

    partial void OnRefreshIntervalChanged(int value)
    {
        Services.Settings.RefreshIntervalMs = value;
        Services.Settings.Save();
        if (System.Windows.Application.Current.MainWindow?.DataContext is MainViewModel main)
        {
            main.Dashboard.UpdateInterval();
        }
    }

    partial void OnCreateRestorePointsChanged(bool value)
    {
        Services.Settings.CreateRestorePoints = value;
        Services.Settings.Save();
    }

    [RelayCommand]
    private void OpenDataFolder() => Process.Start(new ProcessStartInfo("explorer.exe", $"\"{DataFolder}\"") { UseShellExecute = true });
}
