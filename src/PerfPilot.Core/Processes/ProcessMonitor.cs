using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using PerfPilot.Core.Native;

namespace PerfPilot.Core.Processes;

public sealed record ProcessEntry(
    ProcessFacts Facts,
    ProcessAssessment Assessment,
    double CpuPercent,
    long PrivateBytes,
    double GpuPercent,
    double DiskBytesPerSecond,
    PerformanceImpact Impact,
    DateTime? StartTime);

/// <summary>
/// Collecte les processus en cours avec leur consommation (CPU, RAM, GPU, disque),
/// leur éditeur, leur signature et leur classification. Les informations statiques
/// (chemin, signature, éditeur) sont mises en cache par PID pour limiter le coût.
/// </summary>
public sealed class ProcessMonitor
{
    private readonly ProcessClassifier _classifier;
    private readonly SignatureVerifier _signatures = new();
    private readonly Dictionary<int, StaticInfo> _static = [];
    private readonly Dictionary<int, (long CpuTime, ulong IoBytes, long Timestamp)> _previous = [];
    private Dictionary<int, List<string>> _servicesByPid = [];
    private DateTime _servicesRefreshedAt = DateTime.MinValue;
    private readonly int _selfPid = Environment.ProcessId;
    private readonly int _cpuCount = Environment.ProcessorCount;

    public ProcessMonitor(ProcessClassifier classifier) => _classifier = classifier;

    private sealed record StaticInfo(string? Path, string? Publisher, string? Description, SignatureStatus Signature, string? Signer, int SessionId, int ParentPid, DateTime StartTime);

    public IReadOnlyList<ProcessEntry> Sample(IReadOnlyDictionary<int, double> gpuByProcess, long totalRam)
    {
        RefreshServicesIfNeeded();
        var now = Stopwatch.GetTimestamp();
        var processes = Process.GetProcesses();
        var alive = new HashSet<int>();
        var raw = new List<(ProcessFacts Facts, double Cpu, long Private, double Disk)>(processes.Length);

        foreach (var process in processes)
        {
            using (process)
            {
                int pid;
                string name;
                try
                {
                    pid = process.Id;
                    name = process.ProcessName;
                }
                catch (InvalidOperationException)
                {
                    continue;
                }

                alive.Add(pid);
                var info = GetStatic(pid, process);
                var (cpuTime, ioBytes, privateBytes) = ReadDynamic(pid, process);

                double cpu = 0;
                double disk = 0;
                if (_previous.TryGetValue(pid, out var prev))
                {
                    var elapsedSeconds = (now - prev.Timestamp) / (double)Stopwatch.Frequency;
                    if (elapsedSeconds > 0)
                    {
                        cpu = Math.Clamp((cpuTime - prev.CpuTime) / 10_000_000.0 / elapsedSeconds / _cpuCount * 100, 0, 100);
                        disk = Math.Max(0, (double)(ioBytes - prev.IoBytes) / elapsedSeconds);
                    }
                }

                _previous[pid] = (cpuTime, ioBytes, now);

                var facts = new ProcessFacts
                {
                    Pid = pid,
                    Name = name,
                    Path = info.Path,
                    Publisher = info.Publisher,
                    Description = info.Description,
                    Signature = info.Signature,
                    Signer = info.Signer,
                    SessionId = info.SessionId,
                    ParentPid = info.ParentPid,
                    IsCurrentProcess = pid == _selfPid,
                    HostedServices = _servicesByPid.TryGetValue(pid, out var services) ? services : [],
                };
                raw.Add((facts, cpu, privateBytes, disk));
            }
        }

        // Nettoyage des caches pour les processus terminés.
        foreach (var dead in _previous.Keys.Where(k => !alive.Contains(k)).ToList())
        {
            _previous.Remove(dead);
            _static.Remove(dead);
        }

        // Dépendances : les parents de processus protégés (jeux, anti-triche...) sont protégés aussi.
        var firstPass = raw.Select(r => (r, _classifier.Assess(r.Facts))).ToList();
        var protectedParents = firstPass
            .Where(x => x.Item2.IsProtected && x.Item2.Category == ProcessCategory.Gaming)
            .Select(x => x.r.Facts.ParentPid)
            .ToHashSet();

        var result = new List<ProcessEntry>(raw.Count);
        foreach (var (r, assessment) in firstPass)
        {
            var finalAssessment = assessment;
            if (!assessment.IsProtected && protectedParents.Contains(r.Facts.Pid))
            {
                finalAssessment = _classifier.Assess(r.Facts with { IsParentOfProtected = true });
            }

            var gpu = gpuByProcess.TryGetValue(r.Facts.Pid, out var g) ? g : 0;
            var impact = ProcessClassifier.EstimateImpact(r.Cpu, r.Private, gpu, r.Disk, totalRam);
            result.Add(new ProcessEntry(r.Facts with { IsParentOfProtected = protectedParents.Contains(r.Facts.Pid) }, finalAssessment, r.Cpu, r.Private, gpu, r.Disk, impact, GetStartTime(r.Facts.Pid)));
        }

        return result;
    }

    public DateTime? GetStartTime(int pid) => _static.TryGetValue(pid, out var s) && s.StartTime != DateTime.MinValue ? s.StartTime : null;

    private StaticInfo GetStatic(int pid, Process process)
    {
        if (_static.TryGetValue(pid, out var cached))
        {
            return cached;
        }

        string? path = null;
        int parent = 0;
        DateTime start = DateTime.MinValue;
        using (var handle = NativeMethods.OpenProcess(NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION, false, pid))
        {
            if (!handle.IsInvalid)
            {
                path = QueryImagePath(handle);
                if (NativeMethods.NtQueryInformationProcess(handle, 0, out var pbi, Marshal.SizeOf<NativeMethods.PROCESS_BASIC_INFORMATION>(), out _) == 0)
                {
                    parent = (int)pbi.InheritedFromUniqueProcessId;
                }

                if (NativeMethods.GetProcessTimes(handle, out var creation, out _, out _, out _))
                {
                    start = DateTime.FromFileTime(creation);
                }
            }
        }

        NativeMethods.ProcessIdToSessionId(pid, out var session);

        string? publisher = null;
        string? description = null;
        var signature = SignatureStatus.Unknown;
        string? signer = null;
        if (path is not null && File.Exists(path))
        {
            try
            {
                var version = FileVersionInfo.GetVersionInfo(path);
                publisher = string.IsNullOrWhiteSpace(version.CompanyName) ? null : version.CompanyName.Trim();
                description = string.IsNullOrWhiteSpace(version.FileDescription) ? null : version.FileDescription.Trim();
            }
            catch (FileNotFoundException)
            {
            }

            (signature, signer) = _signatures.Verify(path);
        }

        var info = new StaticInfo(path, publisher, description, signature, signer, session, parent, start);
        _static[pid] = info;
        return info;
    }

    private static string? QueryImagePath(SafeProcessHandle handle)
    {
        var buffer = new char[1024];
        uint size = (uint)buffer.Length;
        return NativeMethods.QueryFullProcessImageName(handle, 0, buffer, ref size) ? new string(buffer, 0, (int)size) : null;
    }

    private static (long CpuTime, ulong IoBytes, long PrivateBytes) ReadDynamic(int pid, Process process)
    {
        long cpu = 0;
        ulong io = 0;
        long privateBytes = 0;
        using var handle = NativeMethods.OpenProcess(NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (handle.IsInvalid)
        {
            try
            {
                privateBytes = process.PrivateMemorySize64;
            }
            catch (InvalidOperationException)
            {
            }

            return (0, 0, privateBytes);
        }

        if (NativeMethods.GetProcessTimes(handle, out _, out _, out var kernel, out var user))
        {
            cpu = kernel + user;
        }

        if (NativeMethods.GetProcessIoCounters(handle, out var counters))
        {
            io = counters.ReadTransferCount + counters.WriteTransferCount;
        }

        if (NativeMethods.GetProcessMemoryInfo(handle, out var mem, (uint)Marshal.SizeOf<NativeMethods.PROCESS_MEMORY_COUNTERS_EX>()))
        {
            privateBytes = (long)mem.PrivateUsage.ToUInt64();
        }

        return (cpu, io, privateBytes);
    }

    /// <summary>Liste des services Windows par PID (rafraîchie toutes les 30 s via WMI).</summary>
    private void RefreshServicesIfNeeded()
    {
        if (DateTime.UtcNow - _servicesRefreshedAt < TimeSpan.FromSeconds(30))
        {
            return;
        }

        _servicesRefreshedAt = DateTime.UtcNow;
        var map = new Dictionary<int, List<string>>();
        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT Name, ProcessId FROM Win32_Service WHERE State = 'Running'");
            using var results = searcher.Get();
            foreach (var mo in results)
            {
                using (mo)
                {
                    var pid = Convert.ToInt32(mo["ProcessId"], System.Globalization.CultureInfo.InvariantCulture);
                    if (pid <= 0)
                    {
                        continue;
                    }

                    if (!map.TryGetValue(pid, out var list))
                    {
                        map[pid] = list = [];
                    }

                    list.Add(mo["Name"]?.ToString() ?? "?");
                }
            }

            _servicesByPid = map;
        }
        catch (ManagementException)
        {
        }
        catch (COMException)
        {
        }
    }
}
