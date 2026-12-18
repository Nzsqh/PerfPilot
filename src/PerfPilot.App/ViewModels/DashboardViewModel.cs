using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PerfPilot.App.Services;
using PerfPilot.Core.Common;
using PerfPilot.Core.Monitoring;

namespace PerfPilot.App.ViewModels;

/// <summary>Tableau de bord temps réel : CPU, GPU, RAM, disque + historiques.</summary>
public sealed partial class DashboardViewModel : ViewModelBase
{
    private const int HistoryLength = 60;
    private readonly DispatcherTimer _timer;
    private readonly Action<string> _navigate;
    private readonly Queue<double> _cpu = new();
    private readonly Queue<double> _gpu = new();
    private readonly Queue<double> _ram = new();
    private readonly Queue<double> _disk = new();
    private bool _sampling;

    public DashboardViewModel(AppServices services, Action<string> navigate)
        : base(services)
    {
        _navigate = navigate;
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(Math.Clamp(services.Settings.RefreshIntervalMs, 500, 5000)) };
        _timer.Tick += async (_, _) => await SampleAsync();
        GpuAvailable = services.Monitor.GpuCountersAvailable;
        services.GameMode.StateChanged += (_, _) => System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => OnPropertyChanged(nameof(GameModeActive)));
    }

    [ObservableProperty] private double _cpuPercent;
    [ObservableProperty] private double _gpuPercent;
    [ObservableProperty] private double _ramPercent;
    [ObservableProperty] private double _diskPercent;
    [ObservableProperty] private string _ramText = string.Empty;
    [ObservableProperty] private string _diskText = string.Empty;
    [ObservableProperty] private string _uptimeText = string.Empty;
    [ObservableProperty] private IReadOnlyList<double> _cpuHistory = [];
    [ObservableProperty] private IReadOnlyList<double> _gpuHistory = [];
    [ObservableProperty] private IReadOnlyList<double> _ramHistory = [];
    [ObservableProperty] private IReadOnlyList<double> _diskHistory = [];
    [ObservableProperty] private bool _gpuAvailable;

    public bool GameModeActive => Services.GameMode.IsActive;

    public void UpdateInterval() => _timer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(Services.Settings.RefreshIntervalMs, 500, 5000));

    protected override void OnActivated()
    {
        _timer.Start();
        _ = SampleAsync();
    }

    protected override void OnDeactivated() => _timer.Stop();

    private async Task SampleAsync()
    {
        if (_sampling)
        {
            return;
        }

        _sampling = true;
        try
        {
            var sample = await Task.Run(Services.Monitor.Sample);
            Apply(sample);
        }
        finally
        {
            _sampling = false;
        }
    }

    private void Apply(PerformanceSample s)
    {
        CpuPercent = s.CpuPercent;
        GpuPercent = s.GpuPercent ?? 0;
        RamPercent = s.RamPercent;
        DiskPercent = s.DiskActivePercent;
        var lang = Services.Localizer.Language;
        RamText = $"{ByteSize.Format(s.RamUsedBytes, lang)} / {ByteSize.Format(s.RamTotalBytes, lang)}";
        DiskText = F("dash.diskThroughput", ByteSize.Format((long)s.DiskBytesPerSecond, lang));

        var up = TimeSpan.FromMilliseconds(Environment.TickCount64);
        UptimeText = F("dash.uptimeValue", (int)up.TotalDays, up.Hours, up.Minutes);

        CpuHistory = Push(_cpu, s.CpuPercent);
        GpuHistory = Push(_gpu, s.GpuPercent ?? 0);
        RamHistory = Push(_ram, s.RamPercent);
        DiskHistory = Push(_disk, s.DiskActivePercent);
    }

    private static double[] Push(Queue<double> queue, double value)
    {
        queue.Enqueue(value);
        while (queue.Count > HistoryLength)
        {
            queue.Dequeue();
        }

        return [.. queue];
    }

    [RelayCommand]
    private void Go(string page) => _navigate(page);
}
