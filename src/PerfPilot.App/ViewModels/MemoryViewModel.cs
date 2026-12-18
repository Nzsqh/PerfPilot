using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PerfPilot.App.Services;
using PerfPilot.Core.Common;
using PerfPilot.Core.Monitoring;

namespace PerfPilot.App.ViewModels;

/// <summary>Moniteur détaillé de la RAM et vidage facultatif de la liste de veille.</summary>
public sealed partial class MemoryViewModel : ViewModelBase
{
    private readonly DispatcherTimer _timer;

    public MemoryViewModel(AppServices services)
        : base(services)
    {
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) };
        _timer.Tick += async (_, _) => await RefreshAsync();
    }

    [ObservableProperty] private MemorySnapshot? _snapshot;
    [ObservableProperty] private string _total = "—";
    [ObservableProperty] private string _used = "—";
    [ObservableProperty] private string _available = "—";
    [ObservableProperty] private string _cached = "—";
    [ObservableProperty] private string _standby = "—";
    [ObservableProperty] private string _modified = "—";
    [ObservableProperty] private string _free = "—";
    [ObservableProperty] private string _compressed = "—";
    [ObservableProperty] private string _committed = "—";
    [ObservableProperty] private double _usedPercent;
    [ObservableProperty] private double _cachedPercent;
    [ObservableProperty] private double _freePercent;
    [ObservableProperty] private string _relevanceText = string.Empty;
    [ObservableProperty] private bool _purgeRelevant;
    [ObservableProperty] private string? _purgeResult;

    public bool IsElevated => AdminHelper.IsElevated;

    protected override void OnActivated()
    {
        _timer.Start();
        _ = RefreshAsync();
    }

    protected override void OnDeactivated() => _timer.Stop();

    [RelayCommand]
    private async Task RefreshAsync()
    {
        var s = await Task.Run(Services.Memory.GetSnapshot);
        var lang = Services.Localizer.Language;
        Snapshot = s;
        Total = ByteSize.Format(s.TotalBytes, lang);
        Used = ByteSize.Format(s.UsedBytes, lang);
        Available = ByteSize.Format(s.AvailableBytes, lang);
        Cached = ByteSize.Format(s.CachedBytes, lang);
        Standby = ByteSize.Format(s.StandbyBytes, lang);
        Modified = ByteSize.Format(s.ModifiedBytes, lang);
        Free = ByteSize.Format(s.FreeBytes, lang);
        Compressed = ByteSize.Format(s.CompressedBytes, lang);
        Committed = $"{ByteSize.Format(s.CommittedBytes, lang)} / {ByteSize.Format(s.CommitLimitBytes, lang)}";
        if (s.TotalBytes > 0)
        {
            UsedPercent = s.UsedBytes * 100.0 / s.TotalBytes;
            CachedPercent = s.CachedBytes * 100.0 / s.TotalBytes;
            FreePercent = s.FreeBytes * 100.0 / s.TotalBytes;
        }

        PurgeRelevant = MemoryService.IsStandbyPurgeRelevant(s);
        RelevanceText = PurgeRelevant ? T("memory.relevance.yes") : T("memory.relevance.no");
    }

    [RelayCommand]
    private async Task PurgeAsync()
    {
        if (!AdminHelper.IsElevated)
        {
            Services.Dialogs.Info(T("memory.purge.title"), T("memory.purge.needAdmin"));
            return;
        }

        var details = new[] { T("memory.pros"), T("memory.cons") };
        if (!Services.Dialogs.Confirm(T("memory.purge.title"), PurgeRelevant ? T("memory.purge.confirmRelevant") : T("memory.purge.confirmNotRelevant"), details))
        {
            return;
        }

        await RunBusyAsync(async () =>
        {
            var result = await Task.Run(Services.Memory.PurgeStandbyList);
            var lang = Services.Localizer.Language;
            PurgeResult = result.Success
                ? F("memory.purge.result", ByteSize.Format(result.FreeBefore, lang), ByteSize.Format(result.FreeAfter, lang))
                : T(result.MessageKey);
            Services.History.Add("memory", PurgeResult, result.Success);
            await RefreshAsync();
        });
    }
}
