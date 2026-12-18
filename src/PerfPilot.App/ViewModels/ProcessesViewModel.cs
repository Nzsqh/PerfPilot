using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PerfPilot.App.Services;
using PerfPilot.Core.Common;
using PerfPilot.Core.Processes;

namespace PerfPilot.App.ViewModels;

public sealed partial class ProcessItemViewModel : ObservableObject
{
    public ProcessItemViewModel(int pid) => Pid = pid;

    public int Pid { get; }

    [ObservableProperty] private ProcessEntry? _entry;
    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private string _publisher = string.Empty;
    [ObservableProperty] private string _categoryText = string.Empty;
    [ObservableProperty] private string _usefulness = string.Empty;
    [ObservableProperty] private string _reason = string.Empty;
    [ObservableProperty] private string _impactText = string.Empty;
    [ObservableProperty] private string _signatureText = string.Empty;
    [ObservableProperty] private double _cpu;
    [ObservableProperty] private long _memory;
    [ObservableProperty] private double _gpu;
    [ObservableProperty] private double _diskBytes;
    [ObservableProperty] private string _diskText = string.Empty;
    [ObservableProperty] private bool _canTerminate;
    [ObservableProperty] private bool _isProtected;
    [ObservableProperty] private bool _isSuspicious;
    [ObservableProperty] private string? _path;
    [ObservableProperty] private int _impactRank;
}

/// <summary>Gestionnaire de processus intelligent avec classification et protections.</summary>
public sealed partial class ProcessesViewModel : ViewModelBase
{
    private readonly DispatcherTimer _timer;
    private readonly Dictionary<int, ProcessItemViewModel> _byPid = [];

    public ProcessesViewModel(AppServices services)
        : base(services)
    {
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(3) };
        _timer.Tick += async (_, _) => await RefreshAsync();
        BuildFilters();
    }

    public ObservableCollection<ProcessItemViewModel> Processes { get; } = [];

    public ObservableCollection<KeyValuePair<string, string>> Filters { get; } = [];

    [ObservableProperty] private string _selectedFilter = "all";
    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private ProcessItemViewModel? _selected;
    [ObservableProperty] private string _summary = string.Empty;
    [ObservableProperty] private bool _firstLoad = true;

    partial void OnSelectedFilterChanged(string value) => ApplyFilter();

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    protected override void OnActivated()
    {
        _timer.Start();
        _ = RefreshAsync();
    }

    protected override void OnDeactivated() => _timer.Stop();

    protected override void OnLanguageChanged()
    {
        var current = SelectedFilter;
        BuildFilters();
        SelectedFilter = current;
        foreach (var item in _byPid.Values)
        {
            if (item.Entry is not null)
            {
                Fill(item, item.Entry);
            }
        }
    }

    private void BuildFilters()
    {
        Filters.Clear();
        Filters.Add(new("all", T("proc.filter.all")));
        foreach (var category in Enum.GetValues<ProcessCategory>())
        {
            Filters.Add(new(category.ToString(), T("proc.cat." + category)));
        }

        Filters.Add(new("highImpact", T("proc.filter.highImpact")));
    }

    private List<ProcessEntry> _latest = [];

    [RelayCommand]
    private async Task RefreshAsync()
    {
        if (!await Services.ProcessLock.WaitAsync(0))
        {
            return;
        }

        try
        {
            var totalRam = Services.Memory.GetSnapshot().TotalBytes;
            var gpu = Services.Monitor.GpuCountersAvailable ? await Task.Run(() => Services.Monitor.Sample().GpuByProcess) : new Dictionary<int, double>();
            _latest = (await Task.Run(() => Services.Processes.Sample(gpu, totalRam))).ToList();
        }
        finally
        {
            Services.ProcessLock.Release();
        }

        var alive = new HashSet<int>();
        foreach (var entry in _latest)
        {
            alive.Add(entry.Facts.Pid);
            if (!_byPid.TryGetValue(entry.Facts.Pid, out var item))
            {
                item = new ProcessItemViewModel(entry.Facts.Pid);
                _byPid[entry.Facts.Pid] = item;
            }

            Fill(item, entry);
        }

        foreach (var dead in _byPid.Keys.Where(k => !alive.Contains(k)).ToList())
        {
            _byPid.Remove(dead);
        }

        Summary = F("proc.summary", _latest.Count, _latest.Count(e => e.Assessment.IsProtected), _latest.Count(e => e.Assessment.Category == ProcessCategory.Unknown));
        FirstLoad = false;
        ApplyFilter();
    }

    private void Fill(ProcessItemViewModel item, ProcessEntry entry)
    {
        var lang = Services.Localizer.Language;
        item.Entry = entry;
        item.Name = entry.Facts.Name;
        item.Publisher = entry.Facts.Signer?.Split(" | ")[0] ?? entry.Facts.Publisher ?? T("proc.publisherUnknown");
        item.CategoryText = T("proc.cat." + entry.Assessment.Category);
        item.Usefulness = entry.Facts.Description ?? T(entry.Assessment.UsefulnessKey);
        item.Reason = T(entry.Assessment.ReasonKey);
        item.ImpactText = T("impact." + entry.Impact);
        item.ImpactRank = (int)entry.Impact;
        item.SignatureText = T("sig." + entry.Facts.Signature);
        item.Cpu = Math.Round(entry.CpuPercent, 1);
        item.Memory = entry.PrivateBytes;
        item.Gpu = Math.Round(entry.GpuPercent, 1);
        item.DiskBytes = entry.DiskBytesPerSecond;
        item.DiskText = entry.DiskBytesPerSecond < 1024 ? "0" : ByteSize.Format((long)entry.DiskBytesPerSecond, lang) + "/s";
        item.CanTerminate = entry.Assessment.CanTerminate;
        item.IsProtected = entry.Assessment.IsProtected;
        item.IsSuspicious = entry.Assessment.IsSuspicious;
        item.Path = entry.Facts.Path;
    }

    private void ApplyFilter()
    {
        var search = SearchText.Trim();
        var filtered = _byPid.Values.Where(p => p.Entry is not null).Where(p =>
        {
            var e = p.Entry!;
            var categoryOk = SelectedFilter switch
            {
                "all" => true,
                "highImpact" => e.Impact >= PerformanceImpact.Medium,
                _ => e.Assessment.Category.ToString() == SelectedFilter,
            };
            var searchOk = search.Length == 0
                           || p.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
                           || p.Publisher.Contains(search, StringComparison.OrdinalIgnoreCase);
            return categoryOk && searchOk;
        })
        .OrderByDescending(p => p.Cpu + p.Gpu)
        .ThenByDescending(p => p.Memory)
        .ToList();

        var selectedPid = Selected?.Pid;

        // Mise à jour minimale de la collection (évite de reconstruire toute la grille).
        for (int i = Processes.Count - 1; i >= 0; i--)
        {
            if (!filtered.Contains(Processes[i]))
            {
                Processes.RemoveAt(i);
            }
        }

        for (int i = 0; i < filtered.Count; i++)
        {
            var item = filtered[i];
            var index = Processes.IndexOf(item);
            if (index < 0)
            {
                Processes.Insert(i, item);
            }
            else if (index != i)
            {
                Processes.Move(index, i);
            }
        }

        if (selectedPid is not null && _byPid.TryGetValue(selectedPid.Value, out var stillThere))
        {
            Selected = stillThere;
        }
    }

    [RelayCommand]
    private async Task EndProcessAsync(ProcessItemViewModel? item)
    {
        item ??= Selected;
        if (item?.Entry is null)
        {
            return;
        }

        if (!item.CanTerminate)
        {
            Services.Dialogs.Info(T("proc.protected.title"), F("proc.protected.message", item.Name, item.Reason));
            return;
        }

        var details = new List<string>
        {
            F("proc.confirm.publisher", item.Publisher),
            F("proc.confirm.category", item.CategoryText),
            F("proc.confirm.signature", item.SignatureText),
            F("proc.confirm.path", item.Path ?? "?"),
        };
        if (item.Entry.Assessment.Category == ProcessCategory.Unknown)
        {
            details.Add("⚠ " + T("proc.confirm.unknownWarning"));
        }

        if (!Services.Dialogs.Confirm(T("proc.confirm.title"), F("proc.confirm.message", item.Name), details, danger: true))
        {
            return;
        }

        var result = await Task.Run(() => Services.ProcessController.Terminate(item.Entry));
        var message = F("proc.result." + result, item.Name);
        Services.History.Add("process", message, result == ProcessActionResult.Success);
        StatusMessage = message;
        await RefreshAsync();
    }

    [RelayCommand]
    private void OpenLocation(ProcessItemViewModel? item)
    {
        item ??= Selected;
        if (item?.Path is null || !File.Exists(item.Path))
        {
            return;
        }

        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{item.Path}\"") { UseShellExecute = true });
    }
}
