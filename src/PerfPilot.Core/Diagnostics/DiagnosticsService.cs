using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Management;
using System.Runtime.InteropServices;
using System.Xml.Linq;
using Microsoft.Win32;
using PerfPilot.Core.Gaming;
using PerfPilot.Core.Native;

namespace PerfPilot.Core.Diagnostics;

/// <summary>
/// Collecte les informations matérielles et logicielles (WMI, registre, API natives).
/// Toutes les lectures sont tolérantes : une information inaccessible est simplement absente.
/// </summary>
public sealed class DiagnosticsService
{
    private readonly PowerPlanService _power;

    public DiagnosticsService(PowerPlanService power) => _power = power;

    public SystemInfo Collect(int enabledStartupCount)
    {
        var (winName, winVersion, build) = ReadWindowsVersion();
        var activePlan = _power.GetActive();
        var volumes = ReadVolumes();

        return new SystemInfo
        {
            Cpu = ReadCpu(),
            Gpus = ReadGpus(),
            MemoryModules = ReadMemoryModules(),
            TotalMemoryBytes = ReadTotalMemory(),
            Disks = ReadDisks(),
            Volumes = volumes,
            Temperatures = ReadTemperatures(),
            WindowsName = winName,
            WindowsVersion = winVersion,
            WindowsBuild = build,
            Uptime = TimeSpan.FromMilliseconds(Environment.TickCount64),
            ActivePowerPlan = activePlan,
            ActivePowerPlanName = activePlan is null ? null : _power.GetPlans().FirstOrDefault(p => p.Id == activePlan)?.Name,
            GameModeEnabled = ReadGameMode(),
            OnBattery = _power.IsOnBattery(),
            EnabledStartupCount = enabledStartupCount,
            LastBootDuration = ReadLastBootDuration(),
        };
    }

    private static IEnumerable<ManagementObject> Query(string wql, string scope = @"root\cimv2")
    {
        var list = new List<ManagementObject>();
        try
        {
            using var searcher = new ManagementObjectSearcher(new ManagementScope(scope), new ObjectQuery(wql));
            foreach (var o in searcher.Get())
            {
                if (o is ManagementObject mo)
                {
                    list.Add(mo);
                }
            }
        }
        catch (Exception ex) when (ex is ManagementException or COMException or UnauthorizedAccessException)
        {
        }

        return list;
    }

    private static CpuInfo ReadCpu()
    {
        foreach (var mo in Query("SELECT Name, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed FROM Win32_Processor"))
        {
            using (mo)
            {
                return new CpuInfo(
                    (mo["Name"]?.ToString() ?? "?").Trim(),
                    ToInt(mo["NumberOfCores"]) ?? 0,
                    ToInt(mo["NumberOfLogicalProcessors"]) ?? Environment.ProcessorCount,
                    ToInt(mo["MaxClockSpeed"]) ?? 0);
            }
        }

        return new CpuInfo("?", 0, Environment.ProcessorCount, 0);
    }

    private static List<GpuInfo> ReadGpus()
    {
        var vram = ReadVramFromRegistry();
        var list = new List<GpuInfo>();
        foreach (var mo in Query("SELECT Name, DriverVersion, DriverDate, AdapterRAM FROM Win32_VideoController"))
        {
            using (mo)
            {
                var name = mo["Name"]?.ToString() ?? "?";
                DateTime? date = null;
                if (mo["DriverDate"] is string dateText && dateText.Length >= 8)
                {
                    try
                    {
                        date = ManagementDateTimeConverter.ToDateTime(dateText);
                    }
                    catch (ArgumentOutOfRangeException)
                    {
                    }
                }

                long? memory = vram.TryGetValue(name, out var v) ? v : ToLong(mo["AdapterRAM"]);
                list.Add(new GpuInfo(name, mo["DriverVersion"]?.ToString(), date, memory is > 0 ? memory : null));
            }
        }

        return list;
    }

    /// <summary>AdapterRAM (WMI) plafonne à 4 Go ; la valeur exacte est dans la clé du pilote.</summary>
    private static Dictionary<string, long> ReadVramFromRegistry()
    {
        var result = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var classKey = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (classKey is null)
            {
                return result;
            }

            foreach (var sub in classKey.GetSubKeyNames().Where(n => n.All(char.IsDigit)))
            {
                using var key = classKey.OpenSubKey(sub);
                var desc = key?.GetValue("DriverDesc")?.ToString();
                var size = key?.GetValue("HardwareInformation.qwMemorySize");
                if (desc is not null && size is long bytes && bytes > 0)
                {
                    result[desc] = bytes;
                }
            }
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException)
        {
        }

        return result;
    }

    private static List<MemoryModuleInfo> ReadMemoryModules()
    {
        var list = new List<MemoryModuleInfo>();
        foreach (var mo in Query("SELECT Capacity, Speed, ConfiguredClockSpeed, Manufacturer FROM Win32_PhysicalMemory"))
        {
            using (mo)
            {
                list.Add(new MemoryModuleInfo(
                    ToLong(mo["Capacity"]) ?? 0,
                    ToInt(mo["Speed"]),
                    ToInt(mo["ConfiguredClockSpeed"]),
                    mo["Manufacturer"]?.ToString()?.Trim()));
            }
        }

        return list;
    }

    private static long ReadTotalMemory()
    {
        var mem = new NativeMethods.MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<NativeMethods.MEMORYSTATUSEX>() };
        return NativeMethods.GlobalMemoryStatusEx(ref mem) ? (long)mem.ullTotalPhys : 0;
    }

    private static List<PhysicalDiskInfo> ReadDisks()
    {
        var systemDiskNumbers = ReadSystemDiskNumbers();
        var list = new List<PhysicalDiskInfo>();
        foreach (var mo in Query("SELECT * FROM MSFT_PhysicalDisk", @"root\Microsoft\Windows\Storage"))
        {
            using (mo)
            {
                var media = ToInt(mo["MediaType"]) switch
                {
                    3 => DiskMediaKind.Hdd,
                    4 => ToInt(mo["BusType"]) == 17 ? DiskMediaKind.NvmeSsd : DiskMediaKind.Ssd,
                    _ => ToInt(mo["BusType"]) == 17 ? DiskMediaKind.NvmeSsd : DiskMediaKind.Unknown,
                };
                var health = ToInt(mo["HealthStatus"]) switch
                {
                    0 => DiskHealth.Healthy,
                    1 => DiskHealth.Warning,
                    2 => DiskHealth.Unhealthy,
                    _ => DiskHealth.Unknown,
                };

                int? temperature = null;
                int? wear = null;
                try
                {
                    foreach (var rel in mo.GetRelated("MSFT_StorageReliabilityCounter"))
                    {
                        using (rel)
                        {
                            temperature = ToInt(rel["Temperature"]) is > 0 and var t ? t : null;
                            wear = ToInt(rel["Wear"]);
                        }
                    }
                }
                catch (Exception ex) when (ex is ManagementException or COMException or UnauthorizedAccessException)
                {
                    // Compteurs de fiabilité : droits administrateur requis.
                }

                var deviceId = mo["DeviceId"]?.ToString();
                list.Add(new PhysicalDiskInfo(
                    mo["FriendlyName"]?.ToString() ?? "?",
                    media,
                    health,
                    ToLong(mo["Size"]) ?? 0,
                    temperature,
                    wear,
                    deviceId is not null && systemDiskNumbers.Contains(deviceId)));
            }
        }

        return list;
    }

    private static HashSet<string> ReadSystemDiskNumbers()
    {
        var result = new HashSet<string>();
        var systemDrive = (Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\").TrimEnd('\\');
        foreach (var mo in Query($"SELECT DiskNumber FROM MSFT_Partition WHERE DriveLetter = '{systemDrive[0]}'", @"root\Microsoft\Windows\Storage"))
        {
            using (mo)
            {
                if (mo["DiskNumber"] is not null)
                {
                    result.Add(Convert.ToString(mo["DiskNumber"], CultureInfo.InvariantCulture)!);
                }
            }
        }

        return result;
    }

    private static List<VolumeInfo> ReadVolumes()
    {
        var list = new List<VolumeInfo>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (drive.DriveType == DriveType.Fixed && drive.IsReady)
                {
                    list.Add(new VolumeInfo(drive.Name, drive.VolumeLabel, drive.TotalSize, drive.AvailableFreeSpace));
                }
            }
            catch (IOException)
            {
            }
        }

        return list;
    }

    private static List<TemperatureReading> ReadTemperatures()
    {
        var list = new List<TemperatureReading>();

        // Zones thermiques ACPI (droits administrateur, valeurs indicatives selon la carte mère).
        foreach (var mo in Query("SELECT InstanceName, CurrentTemperature FROM MSAcpi_ThermalZoneTemperature", @"root\WMI"))
        {
            using (mo)
            {
                var raw = ToLong(mo["CurrentTemperature"]);
                if (raw is > 0)
                {
                    var celsius = (raw.Value / 10.0) - 273.15;
                    if (celsius is > 0 and < 150)
                    {
                        list.Add(new TemperatureReading("temp.acpi", mo["InstanceName"]?.ToString() ?? "ACPI", Math.Round(celsius, 1)));
                    }
                }
            }
        }

        // GPU NVIDIA : outil officiel installé avec le pilote.
        var nvidiaSmi = Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe");
        if (File.Exists(nvidiaSmi))
        {
            try
            {
                using var p = Process.Start(new ProcessStartInfo(nvidiaSmi, "--query-gpu=name,temperature.gpu --format=csv,noheader,nounits")
                {
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                });
                if (p is not null)
                {
                    var output = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(3000);
                    foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                    {
                        var parts = line.Split(',');
                        if (parts.Length == 2 && double.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var t))
                        {
                            list.Add(new TemperatureReading("temp.gpu", parts[0].Trim(), t));
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
            }
        }

        return list;
    }

    private static (string Name, string Version, int Build) ReadWindowsVersion()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
        var product = key?.GetValue("ProductName")?.ToString() ?? "Windows";
        var display = key?.GetValue("DisplayVersion")?.ToString() ?? key?.GetValue("ReleaseId")?.ToString() ?? string.Empty;
        _ = int.TryParse(key?.GetValue("CurrentBuild")?.ToString(), out var build);
        var ubr = key?.GetValue("UBR") is int u ? u : 0;
        return (NormalizeProductName(product, build), $"{display} (build {build}.{ubr})".Trim(), build);
    }

    /// <summary>Windows 11 indique encore "Windows 10" dans ProductName : on corrige selon le numéro de build.</summary>
    public static string NormalizeProductName(string productName, int build) =>
        build >= 22000 ? productName.Replace("Windows 10", "Windows 11", StringComparison.OrdinalIgnoreCase) : productName;

    private static bool? ReadGameMode()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\GameBar");
        return key?.GetValue("AutoGameModeEnabled") switch
        {
            int v => v != 0,
            null => true, // Valeur absente : Mode Jeu activé par défaut sur Windows 10/11 récents.
            _ => null,
        };
    }

    private static TimeSpan? ReadLastBootDuration()
    {
        try
        {
            var query = new EventLogQuery("Microsoft-Windows-Diagnostics-Performance/Operational", PathType.LogName, "*[System[(EventID=100)]]")
            {
                ReverseDirection = true,
            };
            using var reader = new EventLogReader(query);
            using var record = reader.ReadEvent();
            if (record is null)
            {
                return null;
            }

            XNamespace ns = "http://schemas.microsoft.com/win/2004/08/events/event";
            var boot = XDocument.Parse(record.ToXml()).Descendants(ns + "Data").FirstOrDefault(d => (string?)d.Attribute("Name") == "BootTime");
            return boot is not null && long.TryParse(boot.Value, out var ms) ? TimeSpan.FromMilliseconds(ms) : null;
        }
        catch (Exception ex) when (ex is EventLogException or UnauthorizedAccessException or System.Xml.XmlException)
        {
            return null;
        }
    }

    private static int? ToInt(object? value)
    {
        try
        {
            return value is null ? null : Convert.ToInt32(value, CultureInfo.InvariantCulture);
        }
        catch (Exception ex) when (ex is FormatException or InvalidCastException or OverflowException)
        {
            return null;
        }
    }

    private static long? ToLong(object? value)
    {
        try
        {
            return value is null ? null : Convert.ToInt64(value, CultureInfo.InvariantCulture);
        }
        catch (Exception ex) when (ex is FormatException or InvalidCastException or OverflowException)
        {
            return null;
        }
    }
}
