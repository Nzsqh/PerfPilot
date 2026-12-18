using System.Diagnostics;
using System.Runtime.InteropServices;
using PerfPilot.Core.Common;
using PerfPilot.Core.Native;

namespace PerfPilot.Core.Monitoring;

public sealed record MemorySnapshot(
    long TotalBytes,
    long AvailableBytes,
    long UsedBytes,
    long CachedBytes,
    long StandbyBytes,
    long ModifiedBytes,
    long FreeBytes,
    long CompressedBytes,
    long CommittedBytes,
    long CommitLimitBytes)
{
    public double UsedPercent => TotalBytes == 0 ? 0 : UsedBytes * 100.0 / TotalBytes;
}

public sealed record StandbyPurgeResult(bool Success, string MessageKey, long FreeBefore, long FreeAfter, long StandbyBefore, long StandbyAfter);

/// <summary>
/// Détail de la mémoire vive et vidage facultatif de la liste de veille (Standby List).
/// La mémoire en cache n'est jamais vidée automatiquement : Windows la réutilise
/// instantanément quand une application en a besoin.
/// </summary>
public sealed class MemoryService : IDisposable
{
    private readonly PdhQuery _pdh = new();

    public MemoryService()
    {
        _pdh.TryAdd("standbyCore", @"\Memory\Standby Cache Core Bytes");
        _pdh.TryAdd("standbyNormal", @"\Memory\Standby Cache Normal Priority Bytes");
        _pdh.TryAdd("standbyReserve", @"\Memory\Standby Cache Reserve Bytes");
        _pdh.TryAdd("modified", @"\Memory\Modified Page List Bytes");
        _pdh.TryAdd("free", @"\Memory\Free & Zero Page List Bytes");
    }

    public MemorySnapshot GetSnapshot()
    {
        _pdh.Collect();

        var mem = new NativeMethods.MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<NativeMethods.MEMORYSTATUSEX>() };
        NativeMethods.GlobalMemoryStatusEx(ref mem);

        long committed = 0;
        long commitLimit = 0;
        if (NativeMethods.GetPerformanceInfo(out var perf, (uint)Marshal.SizeOf<NativeMethods.PERFORMANCE_INFORMATION>()))
        {
            var page = (long)perf.PageSize.ToUInt64();
            committed = (long)perf.CommitTotal.ToUInt64() * page;
            commitLimit = (long)perf.CommitLimit.ToUInt64() * page;
        }

        var standby = (long)((_pdh.Get("standbyCore") ?? 0) + (_pdh.Get("standbyNormal") ?? 0) + (_pdh.Get("standbyReserve") ?? 0));
        var modified = (long)(_pdh.Get("modified") ?? 0);
        var free = (long)(_pdh.Get("free") ?? 0);

        var total = (long)mem.ullTotalPhys;
        var available = (long)mem.ullAvailPhys;

        return new MemorySnapshot(
            total,
            available,
            total - available,
            standby + modified,
            standby,
            modified,
            free,
            GetCompressedBytes(),
            committed,
            commitLimit);
    }

    /// <summary>
    /// La mémoire compressée est détenue par le processus système "Memory Compression".
    /// Sa taille de jeu de travail correspond à la valeur "compressée" du Gestionnaire des tâches.
    /// </summary>
    private static long GetCompressedBytes()
    {
        try
        {
            var processes = Process.GetProcessesByName("Memory Compression");
            try
            {
                return processes.Sum(p => p.WorkingSet64);
            }
            finally
            {
                foreach (var p in processes)
                {
                    p.Dispose();
                }
            }
        }
        catch (InvalidOperationException)
        {
            return 0;
        }
    }

    /// <summary>
    /// Indique s'il est pertinent de proposer le vidage de la liste de veille :
    /// uniquement quand la mémoire réellement libre est très basse alors que la
    /// liste de veille est volumineuse. Dans tous les autres cas, Windows gère mieux seul.
    /// </summary>
    public static bool IsStandbyPurgeRelevant(MemorySnapshot s)
    {
        if (s.TotalBytes <= 0)
        {
            return false;
        }

        var freeRatio = (double)s.FreeBytes / s.TotalBytes;
        var standbyRatio = (double)s.StandbyBytes / s.TotalBytes;
        return freeRatio < 0.03 && standbyRatio > 0.25;
    }

    /// <summary>Vide la liste de veille (nécessite les droits administrateur). Mesure avant/après.</summary>
    public StandbyPurgeResult PurgeStandbyList()
    {
        var before = GetSnapshot();
        if (!AdminHelper.IsElevated)
        {
            return new StandbyPurgeResult(false, "memory.purge.needAdmin", before.FreeBytes, before.FreeBytes, before.StandbyBytes, before.StandbyBytes);
        }

        if (!PrivilegeHelper.Enable("SeProfileSingleProcessPrivilege"))
        {
            return new StandbyPurgeResult(false, "memory.purge.privilegeFailed", before.FreeBytes, before.FreeBytes, before.StandbyBytes, before.StandbyBytes);
        }

        int command = NativeMethods.MemoryPurgeStandbyList;
        var status = NativeMethods.NtSetSystemInformation(NativeMethods.SystemMemoryListInformation, ref command, sizeof(int));
        Thread.Sleep(500);
        var after = GetSnapshot();

        return status == 0
            ? new StandbyPurgeResult(true, "memory.purge.done", before.FreeBytes, after.FreeBytes, before.StandbyBytes, after.StandbyBytes)
            : new StandbyPurgeResult(false, "memory.purge.failed", before.FreeBytes, after.FreeBytes, before.StandbyBytes, after.StandbyBytes);
    }

    public void Dispose() => _pdh.Dispose();
}

internal static class PrivilegeHelper
{
    public static bool Enable(string privilege)
    {
        if (!NativeMethods.OpenProcessToken(NativeMethods.GetCurrentProcess(), NativeMethods.TOKEN_ADJUST_PRIVILEGES | NativeMethods.TOKEN_QUERY, out var token))
        {
            return false;
        }

        using (token)
        {
            if (!NativeMethods.LookupPrivilegeValue(null, privilege, out var luid))
            {
                return false;
            }

            var tp = new NativeMethods.TOKEN_PRIVILEGES { PrivilegeCount = 1, Luid = luid, Attributes = NativeMethods.SE_PRIVILEGE_ENABLED };
            if (!NativeMethods.AdjustTokenPrivileges(token, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero))
            {
                return false;
            }

            // ERROR_NOT_ALL_ASSIGNED (1300) : le privilège n'est pas détenu par le jeton.
            return Marshal.GetLastWin32Error() == 0;
        }
    }
}
