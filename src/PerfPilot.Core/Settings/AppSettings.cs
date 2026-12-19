using PerfPilot.Core.Common;

namespace PerfPilot.Core.Settings;

public sealed class AppSettings
{
    public string Language { get; set; } = "fr";

    public int RefreshIntervalMs { get; set; } = 1000;

    public bool AutoGameMode { get; set; }

    public bool CreateRestorePoints { get; set; } = true;

    public static AppSettings Load() => JsonFile.Read<AppSettings>(AppPaths.SettingsFile) ?? new AppSettings();

    public void Save() => JsonFile.Write(AppPaths.SettingsFile, this);
}
