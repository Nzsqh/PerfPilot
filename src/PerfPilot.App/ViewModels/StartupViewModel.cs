using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PerfPilot.App.Services;
using PerfPilot.Core.Common;
using PerfPilot.Core.Startup;

namespace PerfPilot.App.ViewModels;

public sealed partial class StartupItemViewModel : ObservableObject
{
    public StartupItemViewModel(StartupEntry entry) => Entry = entry;

    [ObservableProperty] private StartupEntry _entry;
    [ObservableProperty] private bool _isEnabled;
    [ObservableProperty] private string _sourceText = string.Empty;
    [ObservableProperty] private string _impactText = string.Empty;
    [ObservableProperty] private string _publisher = string.Empty;
    [ObservableProperty] private bool _locked;
}

/// <summary>Programmes au démarrage : liste, impact mesuré, activation/désactivation réversible.</summary>
public sealed partial class StartupViewModel : ViewModelBase
{
    public StartupViewModel(AppServices services)
        : base(services)
    {
    }

    public ObservableCollection<StartupItemViewModel> Entries { get; } = [];

    [ObservableProperty] private string _summary = string.Empty;
    [ObservableProperty] private bool _impactMeasured;

    protected override void OnActivated() => _ = RefreshAsync();

    protected override void OnLanguageChanged() => _ = RefreshAsync();

    [RelayCommand]
    private Task RefreshAsync() => RunBusyAsync(async () =>
    {
        var entries = await Task.Run(Services.Startup.GetEntries);
        Entries.Clear();
        foreach (var e in entries)
        {
            Entries.Add(new StartupItemViewModel(e)
            {
                IsEnabled = e.Enabled,
                SourceText = T("startup.source." + e.Source),
                ImpactText = e.MeasuredDelay is null ? T("startup.impact.notMeasured") : F("startup.impact.measured", e.MeasuredDelay.Value.TotalSeconds.ToString("0.0", Services.Localizer.Culture)),
                Publisher = e.Publisher ?? T("proc.publisherUnknown"),
                Locked = e.RequiresAdmin && !AdminHelper.IsElevated,
            });
        }

        ImpactMeasured = entries.Any(e => e.MeasuredDelay is not null);
        Summary = F("startup.summary", entries.Count, entries.Count(e => e.Enabled));
    });

    [RelayCommand]
    private void Toggle(StartupItemViewModel? item)
    {
        if (item is null)
        {
            return;
        }

        // La case a déjà changé visuellement : on applique ou on revient en arrière.
        var wanted = item.IsEnabled;
        if (item.Locked)
        {
            item.IsEnabled = !wanted;
            Services.Dialogs.Info(T("startup.title"), T("startup.needAdmin"));
            return;
        }

        var description = F(wanted ? "startup.history.enabled" : "startup.history.disabled", item.Entry.Name);
        if (Services.Startup.SetEnabled(item.Entry, wanted, description))
        {
            item.Entry = item.Entry with { Enabled = wanted };
            StatusMessage = description + " " + T("startup.undoHint");
        }
        else
        {
            item.IsEnabled = !wanted;
            StatusMessage = T("common.failed");
        }

        Summary = F("startup.summary", Entries.Count, Entries.Count(e => e.IsEnabled));
    }
}
