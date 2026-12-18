using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PerfPilot.App.Services;
using PerfPilot.Core.Common;

namespace PerfPilot.App.ViewModels;

public sealed partial class NavItem : ObservableObject
{
    public NavItem(string key, string icon, ViewModelBase page)
    {
        Key = key;
        Icon = icon;
        Page = page;
    }

    public string Key { get; }
    public string TitleKey => "nav." + Key;
    public string Icon { get; }
    public ViewModelBase Page { get; }

    [ObservableProperty]
    private bool _isSelected;
}

public sealed partial class MainViewModel : ObservableObject
{
    private readonly AppServices _services;

    public MainViewModel(AppServices services)
    {
        _services = services;
        Dashboard = new DashboardViewModel(services, Navigate);
        Items =
        [
            new NavItem("dashboard", "\uE80F", Dashboard),
            new NavItem("optimize", "\uE945", new OptimizeViewModel(services, Navigate)),
            new NavItem("cleaner", "\uE74D", new CleanerViewModel(services)),
            new NavItem("processes", "\uE9D9", new ProcessesViewModel(services)),
            new NavItem("memory", "\uE964", new MemoryViewModel(services)),
            new NavItem("gaming", "\uE7FC", new GamingViewModel(services)),
            new NavItem("startup", "\uE7E8", new StartupViewModel(services)),
            new NavItem("diagnostics", "\uE9F9", new DiagnosticsViewModel(services, Navigate)),
            new NavItem("history", "\uE81C", new HistoryViewModel(services)),
            new NavItem("settings", "\uE713", new SettingsViewModel(services)),
        ];

        foreach (var item in Items)
        {
            item.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(NavItem.IsSelected) && s is NavItem { IsSelected: true } selected)
                {
                    SelectPage(selected);
                }
            };
        }

        Items[0].IsSelected = true;
    }

    public DashboardViewModel Dashboard { get; }

    public ObservableCollection<NavItem> Items { get; }

    [ObservableProperty]
    private ViewModelBase? _currentPage;

    public bool IsElevated => AdminHelper.IsElevated;

    public string Version => typeof(MainViewModel).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";

    public void Navigate(string key)
    {
        var item = Items.FirstOrDefault(i => i.Key == key);
        if (item is not null)
        {
            item.IsSelected = true;
        }
    }

    private void SelectPage(NavItem item)
    {
        if (CurrentPage == item.Page)
        {
            return;
        }

        CurrentPage?.Deactivate();
        CurrentPage = item.Page;
        CurrentPage.Activate();
    }

    /// <summary>Met en pause les mesures quand la fenêtre est réduite (consommation minimale).</summary>
    public void SetWindowVisible(bool visible)
    {
        if (visible)
        {
            CurrentPage?.Activate();
        }
        else
        {
            CurrentPage?.Deactivate();
        }
    }

    [RelayCommand]
    private void RestartAsAdmin()
    {
        if (_services.Dialogs.Confirm(_services.T("admin.title"), _services.T("admin.message")) && AdminHelper.TryRestartElevated())
        {
            System.Windows.Application.Current.Shutdown();
        }
    }
}
