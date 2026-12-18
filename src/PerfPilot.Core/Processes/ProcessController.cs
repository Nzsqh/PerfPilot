using System.Diagnostics;
using PerfPilot.Core.Native;

namespace PerfPilot.Core.Processes;

public enum ProcessActionResult
{
    Success,
    Refused,
    NotFound,
    AccessDenied,
    Failed,
}

/// <summary>
/// Actions sur les processus. Chaque action revérifie l'évaluation de sécurité :
/// un processus protégé ne peut jamais être arrêté ni suspendu, même si l'interface le demande.
/// </summary>
public sealed class ProcessController
{
    public static DateTime? GetCreationTime(int pid)
    {
        using var handle = NativeMethods.OpenProcess(NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (handle.IsInvalid || !NativeMethods.GetProcessTimes(handle, out var creation, out _, out _, out _))
        {
            return null;
        }

        return DateTime.FromFileTime(creation);
    }

    /// <summary>Arrête un processus après vérification (catégorie + PID non réutilisé).</summary>
    public ProcessActionResult Terminate(ProcessEntry entry, bool graceful = true)
    {
        if (!entry.Assessment.CanTerminate)
        {
            return ProcessActionResult.Refused;
        }

        if (!StillSame(entry))
        {
            return ProcessActionResult.NotFound;
        }

        try
        {
            using var process = Process.GetProcessById(entry.Facts.Pid);
            if (graceful && process.MainWindowHandle != IntPtr.Zero && process.CloseMainWindow())
            {
                if (process.WaitForExit(5000))
                {
                    return ProcessActionResult.Success;
                }
            }

            process.Kill(entireProcessTree: false);
            return process.WaitForExit(5000) ? ProcessActionResult.Success : ProcessActionResult.Failed;
        }
        catch (ArgumentException)
        {
            return ProcessActionResult.NotFound;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return ProcessActionResult.AccessDenied;
        }
        catch (InvalidOperationException)
        {
            return ProcessActionResult.NotFound;
        }
    }

    /// <summary>Demande la fermeture normale (comme un clic sur la croix). Ne force jamais.</summary>
    public static ProcessActionResult CloseGracefully(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            if (process.MainWindowHandle == IntPtr.Zero)
            {
                return ProcessActionResult.Failed;
            }

            return process.CloseMainWindow() ? ProcessActionResult.Success : ProcessActionResult.Failed;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return ProcessActionResult.NotFound;
        }
    }

    public ProcessActionResult Suspend(ProcessEntry entry)
    {
        if (!entry.Assessment.CanTerminate)
        {
            return ProcessActionResult.Refused;
        }

        return StillSame(entry) ? SetSuspended(entry.Facts.Pid, suspend: true) : ProcessActionResult.NotFound;
    }

    public static ProcessActionResult Resume(int pid) => SetSuspended(pid, suspend: false);

    private static ProcessActionResult SetSuspended(int pid, bool suspend)
    {
        using var handle = NativeMethods.OpenProcess(NativeMethods.PROCESS_SUSPEND_RESUME, false, pid);
        if (handle.IsInvalid)
        {
            return ProcessActionResult.AccessDenied;
        }

        var status = suspend ? NativeMethods.NtSuspendProcess(handle) : NativeMethods.NtResumeProcess(handle);
        return status == 0 ? ProcessActionResult.Success : ProcessActionResult.Failed;
    }

    private static bool StillSame(ProcessEntry entry)
    {
        var expected = entry.StartTime;
        if (expected is null)
        {
            return GetCreationTime(entry.Facts.Pid) is not null;
        }

        var current = GetCreationTime(entry.Facts.Pid);
        return current is not null && current.Value == expected.Value;
    }
}
