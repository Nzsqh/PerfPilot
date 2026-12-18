using System.Globalization;
using System.Text.RegularExpressions;

namespace PerfPilot.Core.Monitoring;

/// <summary>
/// Interprète les instances du compteur "\GPU Engine(*)\Utilization Percentage".
/// Exemple d'instance : "pid_1234_luid_0x00000000_0x0000C1F2_phys_0_eng_0_engtype_3D".
/// Comme le Gestionnaire des tâches, l'utilisation globale est celle du moteur
/// (type de moteur) le plus sollicité.
/// </summary>
public static partial class GpuCounterParser
{
    [GeneratedRegex(@"pid_(?<pid>\d+)_.*engtype_(?<type>[A-Za-z0-9 ]+)$", RegexOptions.CultureInvariant)]
    private static partial Regex InstanceRegex();

    public static bool TryParse(string instance, out int pid, out string engineType)
    {
        var match = InstanceRegex().Match(instance);
        if (!match.Success)
        {
            pid = 0;
            engineType = string.Empty;
            return false;
        }

        pid = int.Parse(match.Groups["pid"].Value, CultureInfo.InvariantCulture);
        engineType = match.Groups["type"].Value;
        return true;
    }

    /// <summary>Utilisation globale du GPU (0-100).</summary>
    public static double ComputeTotal(IEnumerable<(string Instance, double Value)> samples)
    {
        var byEngine = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var (instance, value) in samples)
        {
            if (!TryParse(instance, out _, out var type))
            {
                continue;
            }

            byEngine[type] = byEngine.GetValueOrDefault(type) + value;
        }

        return byEngine.Count == 0 ? 0 : Math.Clamp(byEngine.Values.Max(), 0, 100);
    }

    /// <summary>Utilisation GPU par processus (moteur le plus sollicité de chaque processus).</summary>
    public static Dictionary<int, double> ComputePerProcess(IEnumerable<(string Instance, double Value)> samples)
    {
        var perPidEngine = new Dictionary<(int, string), double>();
        foreach (var (instance, value) in samples)
        {
            if (!TryParse(instance, out var pid, out var type))
            {
                continue;
            }

            var key = (pid, type.ToUpperInvariant());
            perPidEngine[key] = perPidEngine.GetValueOrDefault(key) + value;
        }

        var result = new Dictionary<int, double>();
        foreach (var ((pid, _), value) in perPidEngine)
        {
            result[pid] = Math.Clamp(Math.Max(result.GetValueOrDefault(pid), value), 0, 100);
        }

        return result;
    }
}
