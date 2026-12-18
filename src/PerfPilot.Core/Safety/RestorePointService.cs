using System.Management;
using System.Runtime.InteropServices;
using PerfPilot.Core.Common;

namespace PerfPilot.Core.Safety;

public enum RestorePointResult
{
    Created,
    SkippedFrequencyLimit,
    NeedsAdmin,
    Disabled,
    Failed,
}

/// <summary>
/// Création d'un point de restauration Windows avant les modifications système sensibles.
/// Windows limite par défaut la création à un point toutes les 24 h : dans ce cas,
/// le résultat l'indique honnêtement au lieu de prétendre qu'un point a été créé.
/// </summary>
public sealed class RestorePointService
{
    private const int ModifySettings = 12;
    private const int BeginSystemChange = 100;

    public RestorePointResult Create(string description)
    {
        if (!AdminHelper.IsElevated)
        {
            return RestorePointResult.NeedsAdmin;
        }

        try
        {
            var before = GetLatestSequence();

            using var restoreClass = new ManagementClass(new ManagementScope(@"\\.\root\default"), new ManagementPath("SystemRestore"), null);
            using var inParams = restoreClass.GetMethodParameters("CreateRestorePoint");
            inParams["Description"] = description;
            inParams["RestorePointType"] = ModifySettings;
            inParams["EventType"] = BeginSystemChange;
            using var outParams = restoreClass.InvokeMethod("CreateRestorePoint", inParams, null);
            var code = Convert.ToUInt32(outParams?["ReturnValue"] ?? 1u, System.Globalization.CultureInfo.InvariantCulture);

            if (code == 1058)
            {
                // ERROR_SERVICE_DISABLED : la protection du système est désactivée.
                return RestorePointResult.Disabled;
            }

            if (code != 0)
            {
                return RestorePointResult.Failed;
            }

            var after = GetLatestSequence();
            return after > before ? RestorePointResult.Created : RestorePointResult.SkippedFrequencyLimit;
        }
        catch (ManagementException)
        {
            return RestorePointResult.Failed;
        }
        catch (COMException)
        {
            return RestorePointResult.Failed;
        }
        catch (UnauthorizedAccessException)
        {
            return RestorePointResult.NeedsAdmin;
        }
    }

    private static long GetLatestSequence()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(new ManagementScope(@"\\.\root\default"), new ObjectQuery("SELECT SequenceNumber FROM SystemRestore"));
            using var results = searcher.Get();
            long max = 0;
            foreach (var mo in results)
            {
                using (mo)
                {
                    max = Math.Max(max, Convert.ToInt64(mo["SequenceNumber"], System.Globalization.CultureInfo.InvariantCulture));
                }
            }

            return max;
        }
        catch (Exception ex) when (ex is ManagementException or COMException or UnauthorizedAccessException)
        {
            return 0;
        }
    }
}
