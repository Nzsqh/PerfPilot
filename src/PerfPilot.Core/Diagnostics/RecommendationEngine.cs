using PerfPilot.Core.Gaming;

namespace PerfPilot.Core.Diagnostics;

public enum RecommendationSeverity
{
    Info,
    Suggestion,
    Warning,
    Critical,
}

/// <summary>Où l'utilisateur peut agir pour suivre la recommandation.</summary>
public enum RecommendationTarget
{
    None,
    Cleaner,
    Startup,
    Gaming,
    Memory,
    Manual,
}

/// <summary>
/// Recommandation justifiée : la clé de détail est traduite avec les valeurs mesurées
/// (arguments) pour que l'utilisateur voie pourquoi elle est proposée.
/// </summary>
public sealed record Recommendation(
    string Id,
    RecommendationSeverity Severity,
    string TitleKey,
    string DetailKey,
    IReadOnlyList<object> DetailArgs,
    RecommendationTarget Target);

/// <summary>
/// Détecte les problèmes de performances à partir de mesures réelles. Aucune recommandation
/// « miracle » : seulement des constats vérifiables (espace disque, RAM, pilotes, etc.).
/// </summary>
public static class RecommendationEngine
{
    public static IReadOnlyList<Recommendation> Analyze(SystemInfo info, DateTime now)
    {
        var list = new List<Recommendation>();

        foreach (var volume in info.Volumes)
        {
            if (volume.FreePercent < 5)
            {
                list.Add(new("disk-critical-" + volume.Name, RecommendationSeverity.Critical, "rec.diskFull", "rec.diskFull.detail",
                    [volume.Name, Math.Round(volume.FreePercent, 1)], RecommendationTarget.Cleaner));
            }
            else if (volume.FreePercent < 15)
            {
                list.Add(new("disk-low-" + volume.Name, RecommendationSeverity.Warning, "rec.diskLow", "rec.diskLow.detail",
                    [volume.Name, Math.Round(volume.FreePercent, 1)], RecommendationTarget.Cleaner));
            }
        }

        var totalGb = info.TotalMemoryBytes / (1024.0 * 1024 * 1024);
        if (totalGb > 0 && totalGb < 7.5)
        {
            list.Add(new("ram-small", RecommendationSeverity.Warning, "rec.ramSmall", "rec.ramSmall.detail",
                [Math.Round(totalGb, 1)], RecommendationTarget.Manual));
        }

        // Fréquence configurée inférieure à la fréquence nominale : profil XMP/EXPO probablement désactivé.
        var rated = info.MemoryModules.Where(m => m.RatedSpeedMHz is > 0).Select(m => m.RatedSpeedMHz!.Value).DefaultIfEmpty(0).Min();
        var configured = info.MemoryModules.Where(m => m.ConfiguredSpeedMHz is > 0).Select(m => m.ConfiguredSpeedMHz!.Value).DefaultIfEmpty(0).Min();
        if (rated > 0 && configured > 0 && configured < rated * 0.9)
        {
            list.Add(new("ram-xmp", RecommendationSeverity.Suggestion, "rec.ramXmp", "rec.ramXmp.detail",
                [configured, rated], RecommendationTarget.Manual));
        }

        if (info.MemoryModules.Count == 1 && totalGb >= 8)
        {
            list.Add(new("ram-single", RecommendationSeverity.Info, "rec.ramSingle", "rec.ramSingle.detail",
                [], RecommendationTarget.Manual));
        }

        foreach (var gpu in info.Gpus.Where(g => g.DriverDate is not null && IsDedicated(g.Name)))
        {
            var age = now - gpu.DriverDate!.Value;
            if (age.TotalDays > 365)
            {
                list.Add(new("gpu-driver-" + gpu.Name, RecommendationSeverity.Suggestion, "rec.gpuDriverOld", "rec.gpuDriverOld.detail",
                    [gpu.Name, gpu.DriverDate.Value.ToShortDateString(), (int)(age.TotalDays / 30)], RecommendationTarget.Manual));
            }
        }

        foreach (var disk in info.Disks)
        {
            if (disk.Health is DiskHealth.Warning or DiskHealth.Unhealthy)
            {
                list.Add(new("disk-health-" + disk.Name, RecommendationSeverity.Critical, "rec.diskHealth", "rec.diskHealth.detail",
                    [disk.Name], RecommendationTarget.Manual));
            }

            if (disk.WearPercent is >= 80)
            {
                list.Add(new("disk-wear-" + disk.Name, RecommendationSeverity.Warning, "rec.diskWear", "rec.diskWear.detail",
                    [disk.Name, disk.WearPercent.Value], RecommendationTarget.Manual));
            }

            if (disk.HostsSystemDrive && disk.Media == DiskMediaKind.Hdd)
            {
                list.Add(new("system-hdd", RecommendationSeverity.Suggestion, "rec.systemHdd", "rec.systemHdd.detail",
                    [disk.Name], RecommendationTarget.Manual));
            }
        }

        if (info.Uptime.TotalDays >= 7)
        {
            list.Add(new("uptime", RecommendationSeverity.Suggestion, "rec.uptime", "rec.uptime.detail",
                [(int)info.Uptime.TotalDays], RecommendationTarget.Manual));
        }

        if (info.ActivePowerPlan == PowerPlanService.PowerSaver && !info.OnBattery)
        {
            list.Add(new("power-saver", RecommendationSeverity.Warning, "rec.powerSaver", "rec.powerSaver.detail",
                [], RecommendationTarget.Gaming));
        }

        if (info.GameModeEnabled == false)
        {
            list.Add(new("game-mode-off", RecommendationSeverity.Suggestion, "rec.gameModeOff", "rec.gameModeOff.detail",
                [], RecommendationTarget.Gaming));
        }

        if (info.EnabledStartupCount >= 12)
        {
            list.Add(new("startup-many", RecommendationSeverity.Suggestion, "rec.startupMany", "rec.startupMany.detail",
                [info.EnabledStartupCount], RecommendationTarget.Startup));
        }

        foreach (var temp in info.Temperatures.Where(t => t.SourceKey == "temp.gpu" && t.Celsius >= 85))
        {
            list.Add(new("gpu-hot-" + temp.Name, RecommendationSeverity.Warning, "rec.gpuHot", "rec.gpuHot.detail",
                [temp.Name, temp.Celsius], RecommendationTarget.Manual));
        }

        return list.OrderByDescending(r => r.Severity).ToList();
    }

    private static bool IsDedicated(string gpuName) =>
        gpuName.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase)
        || gpuName.Contains("Radeon RX", StringComparison.OrdinalIgnoreCase)
        || gpuName.Contains("Arc", StringComparison.OrdinalIgnoreCase);
}
