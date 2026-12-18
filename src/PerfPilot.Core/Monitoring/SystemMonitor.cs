using PerfPilot.Core.Native;

namespace PerfPilot.Core.Monitoring;

public sealed record PerformanceSample(
    DateTime Timestamp,
    double CpuPercent,
    double? GpuPercent,
    double RamPercent,
    long RamUsedBytes,
    long RamTotalBytes,
    double DiskActivePercent,
    double DiskBytesPerSecond,
    IReadOnlyDictionary<int, double> GpuByProcess);

/// <summary>
/// Mesure en temps réel du CPU, du GPU, de la RAM et des disques via les compteurs Windows.
/// Une seule requête PDH est réutilisée pour limiter la consommation de ressources.
/// </summary>
public sealed class SystemMonitor : IDisposable
{
    private readonly PdhQuery _pdh = new();
    private readonly bool _hasGpu;

    public SystemMonitor()
    {
        if (!_pdh.TryAdd("cpu", @"\Processor Information(_Total)\% Processor Utility"))
        {
            _pdh.TryAdd("cpu", @"\Processor(_Total)\% Processor Time");
        }

        _pdh.TryAdd("diskIdle", @"\PhysicalDisk(_Total)\% Idle Time");
        _pdh.TryAdd("diskBytes", @"\PhysicalDisk(_Total)\Disk Bytes/sec");
        _hasGpu = _pdh.TryAdd("gpu", @"\GPU Engine(*)\Utilization Percentage");

        // Première collecte : les compteurs de taux ont besoin de deux échantillons.
        _pdh.Collect();
    }

    public bool GpuCountersAvailable => _hasGpu;

    public PerformanceSample Sample()
    {
        _pdh.Collect();

        var cpu = Math.Clamp(_pdh.Get("cpu") ?? 0, 0, 100);
        var idle = _pdh.Get("diskIdle");
        var diskActive = idle is null ? 0 : Math.Clamp(100 - idle.Value, 0, 100);
        var diskBytes = _pdh.Get("diskBytes") ?? 0;

        double? gpu = null;
        IReadOnlyDictionary<int, double> gpuByProcess = new Dictionary<int, double>();
        if (_hasGpu)
        {
            var samples = _pdh.GetArray("gpu");
            gpu = GpuCounterParser.ComputeTotal(samples);
            gpuByProcess = GpuCounterParser.ComputePerProcess(samples);
        }

        var mem = new NativeMethods.MEMORYSTATUSEX { dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.MEMORYSTATUSEX>() };
        NativeMethods.GlobalMemoryStatusEx(ref mem);
        var total = (long)mem.ullTotalPhys;
        var used = total - (long)mem.ullAvailPhys;

        return new PerformanceSample(
            DateTime.Now,
            cpu,
            gpu,
            total == 0 ? 0 : used * 100.0 / total,
            used,
            total,
            diskActive,
            diskBytes,
            gpuByProcess);
    }

    public void Dispose() => _pdh.Dispose();
}
