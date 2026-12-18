using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PerfPilot.App.Services;
using PerfPilot.Core.Common;
using PerfPilot.Core.Diagnostics;

namespace PerfPilot.App.ViewModels;

public sealed record InfoRow(string Label, string Value);

public sealed record RecommendationRow(string Title, string Detail, string SeverityText, RecommendationSeverity Severity, RecommendationTarget Target, string? ActionText);

/// <summary>Diagnostic système complet + recommandations justifiées.</summary>
public sealed partial class DiagnosticsViewModel : ViewModelBase
{
    private readonly Action<string> _navigate;
    private SystemInfo? _info;

    public DiagnosticsViewModel(AppServices services, Action<string> navigate)
        : base(services) => _navigate = navigate;

    public ObservableCollection<InfoRow> Hardware { get; } = [];
    public ObservableCollection<InfoRow> Storage { get; } = [];
    public ObservableCollection<InfoRow> SystemRows { get; } = [];
    public ObservableCollection<InfoRow> Temperatures { get; } = [];
    public ObservableCollection<RecommendationRow> Recommendations { get; } = [];

    [ObservableProperty] private bool _loaded;
    [ObservableProperty] private bool _noRecommendation;

    public bool IsElevated => AdminHelper.IsElevated;

    protected override void OnActivated()
    {
        if (!Loaded)
        {
            _ = RefreshAsync();
        }
    }

    protected override void OnLanguageChanged()
    {
        if (_info is not null)
        {
            Fill(_info);
        }
    }

    [RelayCommand]
    private Task RefreshAsync() => RunBusyAsync(async () =>
    {
        StatusMessage = T("diag.loading");
        _info = await Task.Run(() =>
        {
            var startup = Services.Startup.GetEntries().Count(e => e.Enabled);
            return Services.Diagnostics.Collect(startup);
        });
        Fill(_info);
        Loaded = true;
        StatusMessage = null;
    });

    private void Fill(SystemInfo info)
    {
        var lang = Services.Localizer.Language;
        var na = T("common.notAvailable");

        Hardware.Clear();
        Hardware.Add(new(T("diag.cpu"), $"{info.Cpu.Name}"));
        Hardware.Add(new(T("diag.cpuCores"), F("diag.cpuCoresValue", info.Cpu.Cores, info.Cpu.LogicalProcessors, info.Cpu.MaxClockMHz)));
        foreach (var gpu in info.Gpus)
        {
            Hardware.Add(new(T("diag.gpu"), gpu.Name + (gpu.DedicatedMemoryBytes is long m ? $" ({ByteSize.Format(m, lang)})" : string.Empty)));
            Hardware.Add(new(T("diag.gpuDriver"), $"{gpu.DriverVersion ?? na}" + (gpu.DriverDate is DateTime d ? $" — {d.ToShortDateString()}" : string.Empty)));
        }

        Hardware.Add(new(T("diag.ram"), ByteSize.Format(info.TotalMemoryBytes, lang)));
        var speeds = info.MemoryModules.Where(m => m.ConfiguredSpeedMHz is > 0).Select(m => m.ConfiguredSpeedMHz!.Value).Distinct().ToList();
        var rated = info.MemoryModules.Where(m => m.RatedSpeedMHz is > 0).Select(m => m.RatedSpeedMHz!.Value).Distinct().ToList();
        Hardware.Add(new(T("diag.ramSpeed"), speeds.Count == 0 ? na : F("diag.ramSpeedValue", string.Join("/", speeds), rated.Count == 0 ? "?" : string.Join("/", rated), info.MemoryModules.Count)));

        Storage.Clear();
        foreach (var disk in info.Disks)
        {
            var value = $"{T("disk.media." + disk.Media)} · {ByteSize.Format(disk.SizeBytes, lang)} · {T("disk.health." + disk.Health)}";
            if (disk.WearPercent is int wear)
            {
                value += " · " + F("diag.wear", wear);
            }

            Storage.Add(new(disk.Name + (disk.HostsSystemDrive ? " (" + T("diag.systemDisk") + ")" : string.Empty), value));
        }

        foreach (var volume in info.Volumes)
        {
            Storage.Add(new(F("diag.volume", volume.Name, volume.Label), F("diag.volumeValue", ByteSize.Format(volume.FreeBytes, lang), ByteSize.Format(volume.TotalBytes, lang), volume.FreePercent.ToString("0", Services.Localizer.Culture))));
        }

        SystemRows.Clear();
        SystemRows.Add(new(T("diag.windows"), $"{info.WindowsName} {info.WindowsVersion}"));
        SystemRows.Add(new(T("diag.uptime"), F("dash.uptimeValue", (int)info.Uptime.TotalDays, info.Uptime.Hours, info.Uptime.Minutes)));
        SystemRows.Add(new(T("diag.powerPlan"), info.ActivePowerPlanName ?? na));
        SystemRows.Add(new(T("diag.gameMode"), info.GameModeEnabled switch { true => T("common.enabled"), false => T("common.disabled"), _ => na }));
        SystemRows.Add(new(T("diag.bootTime"), info.LastBootDuration is TimeSpan b ? F("diag.seconds", b.TotalSeconds.ToString("0.0", Services.Localizer.Culture)) : na));
        SystemRows.Add(new(T("diag.startupCount"), info.EnabledStartupCount.ToString(Services.Localizer.Culture)));

        Temperatures.Clear();
        foreach (var t in info.Temperatures)
        {
            Temperatures.Add(new($"{T(t.SourceKey)} — {t.Name}", $"{t.Celsius:0.#} °C"));
        }

        foreach (var disk in info.Disks.Where(d => d.TemperatureCelsius is not null))
        {
            Temperatures.Add(new($"{T("temp.disk")} — {disk.Name}", $"{disk.TemperatureCelsius} °C"));
        }

        if (Temperatures.Count == 0)
        {
            Temperatures.Add(new(T("diag.temps"), AdminHelper.IsElevated ? T("diag.tempsUnavailable") : T("diag.tempsNeedAdmin")));
        }

        Recommendations.Clear();
        foreach (var r in RecommendationEngine.Analyze(info, DateTime.Now))
        {
            Recommendations.Add(new RecommendationRow(
                T(r.TitleKey),
                F(r.DetailKey, [.. r.DetailArgs]),
                T("severity." + r.Severity),
                r.Severity,
                r.Target,
                r.Target is RecommendationTarget.Manual or RecommendationTarget.None ? null : T("diag.goTo." + r.Target)));
        }

        NoRecommendation = Recommendations.Count == 0;
    }

    [RelayCommand]
    private void Go(RecommendationRow? row)
    {
        if (row is null)
        {
            return;
        }

        _navigate(row.Target switch
        {
            RecommendationTarget.Cleaner => "cleaner",
            RecommendationTarget.Startup => "startup",
            RecommendationTarget.Gaming => "gaming",
            RecommendationTarget.Memory => "memory",
            _ => "diagnostics",
        });
    }
}
