namespace PerfPilot.Core.Cleaning;

public enum CleanupCategory
{
    UserTemp,
    WindowsTemp,
    BrowserCache,
    ErrorReports,
    LogFiles,
    ShaderCache,
    RecycleBin,
    Residual,
}

public sealed class CleanupTarget
{
    public required string Id { get; init; }
    public required CleanupCategory Category { get; init; }

    public required string NameKey { get; init; }

    public required string DescriptionKey { get; init; }

    // Avertissement affiché avant le nettoyage (ex. reconstruction des shaders).
    public string? WarningKey { get; init; }

    public bool RequiresAdmin { get; init; }

    // Cible non cochée par défaut : l'utilisateur doit la choisir explicitement.
    public bool OptIn { get; init; }

    // Âge minimal d'un fichier pour être supprimé (évite les fichiers en cours de création).
    public TimeSpan MinAge { get; init; } = TimeSpan.Zero;

    public IReadOnlyList<string> Patterns { get; init; } = ["*"];

    public bool Recursive { get; init; } = true;

    // Supprimer les dossiers devenus vides (jamais le dossier racine lui-même).
    public bool DeleteEmptyDirectories { get; init; } = true;

    // Processus qui verrouillent ces fichiers : la cible est ignorée s'ils sont lancés.
    public IReadOnlyList<string> BlockingProcesses { get; init; } = [];

    public required Func<IEnumerable<string>> RootsProvider { get; init; }
}

public sealed record CleanupFile(string Path, long Size, string Root);

public enum ScanStatus
{
    Ok,
    NothingFound,
    NeedsAdmin,
    BlockedByRunningProcess,
}

public sealed class CleanupScanResult
{
    public required CleanupTarget Target { get; init; }
    public ScanStatus Status { get; init; }
    public IReadOnlyList<CleanupFile> Files { get; init; } = [];
    public long TotalBytes { get; init; }
    public string? BlockingProcess { get; init; }
    public int FileCount => Files.Count;
}

public sealed class CleanupRunResult
{
    public required CleanupTarget Target { get; init; }
    public int DeletedFiles { get; set; }
    public long FreedBytes { get; set; }
    public int SkippedFiles { get; set; }
    public int DeletedDirectories { get; set; }
}
