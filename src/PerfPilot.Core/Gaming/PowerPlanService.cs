using System.Runtime.InteropServices;
using System.Text;
using PerfPilot.Core.Native;
using PerfPilot.Core.Safety;

namespace PerfPilot.Core.Gaming;

public sealed record PowerPlan(Guid Id, string Name);

/// <summary>
/// Modes d'alimentation Windows (API powrprof). Seuls les modes existant réellement
/// sur le PC sont proposés ; aucun mode caché n'est créé ou débloqué.
/// </summary>
public sealed class PowerPlanService : IUndoHandler
{
    public const string KindName = "power-plan";

    public static readonly Guid Balanced = new("381b4222-f694-41f0-9685-ff5bb260df2e");
    public static readonly Guid HighPerformance = new("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");
    public static readonly Guid UltimatePerformance = new("e9a42b02-d5df-448d-aa00-03f14749eb61");
    public static readonly Guid PowerSaver = new("a1841308-3541-4fab-bc81-f71556f20b4a");

    public string Kind => KindName;

    public Guid? GetActive()
    {
        if (NativeMethods.PowerGetActiveScheme(IntPtr.Zero, out var ptr) != 0)
        {
            return null;
        }

        try
        {
            return Marshal.PtrToStructure<Guid>(ptr);
        }
        finally
        {
            NativeMethods.LocalFree(ptr);
        }
    }

    public IReadOnlyList<PowerPlan> GetPlans()
    {
        var plans = new List<PowerPlan>();
        for (uint index = 0; ; index++)
        {
            var buffer = new byte[16];
            uint size = 16;
            if (NativeMethods.PowerEnumerate(IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, NativeMethods.ACCESS_SCHEME, index, buffer, ref size) != 0)
            {
                break;
            }

            var id = new Guid(buffer);
            plans.Add(new PowerPlan(id, ReadName(id)));
        }

        return plans;
    }

    public bool Exists(Guid id) => GetPlans().Any(p => p.Id == id);

    public bool SetActive(Guid id)
    {
        var copy = id;
        return NativeMethods.PowerSetActiveScheme(IntPtr.Zero, ref copy) == 0;
    }

    /// <summary>Meilleur mode "performance" disponible : Performances optimales, sinon Performances élevées.</summary>
    public Guid? GetBestPerformancePlan()
    {
        var plans = GetPlans();
        if (plans.Any(p => p.Id == UltimatePerformance))
        {
            return UltimatePerformance;
        }

        return plans.Any(p => p.Id == HighPerformance) ? HighPerformance : null;
    }

    public bool IsOnBattery()
    {
        return NativeMethods.GetSystemPowerStatus(out var status) && status.ACLineStatus == 0;
    }

    public bool Undo(UndoRecord record) =>
        record.Data.TryGetValue("previous", out var previous) && Guid.TryParse(previous, out var id) && SetActive(id);

    private static string ReadName(Guid id)
    {
        var copy = id;
        uint size = 0;
        NativeMethods.PowerReadFriendlyName(IntPtr.Zero, ref copy, IntPtr.Zero, IntPtr.Zero, null, ref size);
        if (size == 0)
        {
            return id.ToString();
        }

        var buffer = new byte[size];
        if (NativeMethods.PowerReadFriendlyName(IntPtr.Zero, ref copy, IntPtr.Zero, IntPtr.Zero, buffer, ref size) != 0)
        {
            return id.ToString();
        }

        return Encoding.Unicode.GetString(buffer).TrimEnd('\0');
    }
}
