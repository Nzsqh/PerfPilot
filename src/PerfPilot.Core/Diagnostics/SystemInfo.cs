namespace PerfPilot.Core.Diagnostics;

public sealed record CpuInfo(string Name, int Cores, int LogicalProcessors, int MaxClockMHz);

public sealed record GpuInfo(string Name, string? DriverVersion, DateTime? DriverDate, long? DedicatedMemoryBytes);

public sealed record MemoryModuleInfo(long CapacityBytes, int? RatedSpeedMHz, int? ConfiguredSpeedMHz, string? Manufacturer);

public enum DiskMediaKind
{
    Unknown,
    Hdd,
    Ssd,
    NvmeSsd,
}

public enum DiskHealth
{
    Unknown,
    Healthy,
    Warning,
    Unhealthy,
}

public sealed record PhysicalDiskInfo(
    string Name,
    DiskMediaKind Media,
    DiskHealth Health,
    long SizeBytes,
    int? TemperatureCelsius,
    int? WearPercent,
    bool HostsSystemDrive);

public sealed record VolumeInfo(string Name, string Label, long TotalBytes, long FreeBytes)
{
    public double FreePercent => TotalBytes == 0 ? 0 : FreeBytes * 100.0 / TotalBytes;
}

public sealed record TemperatureReading(string SourceKey, string Name, double Celsius);

public sealed record SystemInfo
{
    public required CpuInfo Cpu { get; init; }
    public required IReadOnlyList<GpuInfo> Gpus { get; init; }
    public required IReadOnlyList<MemoryModuleInfo> MemoryModules { get; init; }
    public required long TotalMemoryBytes { get; init; }
    public required IReadOnlyList<PhysicalDiskInfo> Disks { get; init; }
    public required IReadOnlyList<VolumeInfo> Volumes { get; init; }
    public required IReadOnlyList<TemperatureReading> Temperatures { get; init; }
    public required string WindowsName { get; init; }
    public required string WindowsVersion { get; init; }
    public required int WindowsBuild { get; init; }
    public required TimeSpan Uptime { get; init; }
    public Guid? ActivePowerPlan { get; init; }
    public string? ActivePowerPlanName { get; init; }
    public bool? GameModeEnabled { get; init; }
    public bool OnBattery { get; init; }
    public int EnabledStartupCount { get; init; }
    public TimeSpan? LastBootDuration { get; init; }
}
