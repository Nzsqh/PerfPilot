namespace PerfPilot.Core.Common;

/// <summary>
/// Emplacements des données locales de l'application. Tout reste sur le PC de l'utilisateur :
/// aucune donnée n'est envoyée sur Internet.
/// </summary>
public static class AppPaths
{
    private static string? _overrideRoot;

    /// <summary>Permet aux tests (ou à la version portable) d'utiliser un autre dossier.</summary>
    public static void OverrideRoot(string? root) => _overrideRoot = root;

    public static string DataRoot
    {
        get
        {
            var root = _overrideRoot ?? ResolveDefaultRoot();
            Directory.CreateDirectory(root);
            return root;
        }
    }

    public static string SettingsFile => Path.Combine(DataRoot, "settings.json");
    public static string HistoryFile => Path.Combine(DataRoot, "history.jsonl");
    public static string UndoFile => Path.Combine(DataRoot, "undo.json");
    public static string GameProfilesFile => Path.Combine(DataRoot, "game-profiles.json");
    public static string GameSessionFile => Path.Combine(DataRoot, "gamemode-session.json");

    private static string ResolveDefaultRoot()
    {
        // Mode portable : si un fichier "portable.flag" se trouve à côté de l'exécutable,
        // les données sont stockées dans le sous-dossier "data" de l'application.
        var baseDir = AppContext.BaseDirectory;
        if (File.Exists(Path.Combine(baseDir, "portable.flag")))
        {
            return Path.Combine(baseDir, "data");
        }

        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PerfPilot");
    }
}
