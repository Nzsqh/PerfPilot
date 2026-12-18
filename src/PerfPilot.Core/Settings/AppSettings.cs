using PerfPilot.Core.Common;

namespace PerfPilot.Core.Settings;

public sealed class AppSettings
{
    public string Language { get; set; } = "fr";

    /// <summary>Intervalle de rafraîchissement du tableau de bord (ms).</summary>
    public int RefreshIntervalMs { get; set; } = 1000;

    /// <summary>Activer automatiquement le Mode Gaming quand un jeu est détecté.</summary>
    public bool AutoGameMode { get; set; }

    /// <summary>Créer un point de restauration avant les modifications sensibles.</summary>
    public bool CreateRestorePoints { get; set; } = true;

    public static AppSettings Load() => JsonFile.Read<AppSettings>(AppPaths.SettingsFile) ?? new AppSettings();

    public void Save() => JsonFile.Write(AppPaths.SettingsFile, this);
}
