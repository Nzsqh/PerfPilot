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

/// <summary>Une cible de nettoyage : un ensemble de dossiers et de règles de sélection.</summary>
public sealed class CleanupTarget
{
    public required string Id { get; init; }
    public required CleanupCategory Category { get; init; }

    /// <summary>Clé de traduction du nom affiché.</summary>
    public required string NameKey { get; init; }

    public required string DescriptionKey { get; init; }

    /// <summary>Avertissement affiché avant le nettoyage (ex. reconstruction des shaders).</summary>
    public string? WarningKey { get; init; }

    public bool RequiresAdmin { get; init; }

    /// <summary>Cible non cochée par défaut : l'utilisateur doit la choisir explicitement.</summary>
    public bool OptIn { get; init; }

    /// <summary>Âge minimal d'un fichier pour être supprimé (évite les fichiers en cours de création).</summary>
    public TimeSpan MinAge { get; init; } = TimeSpan.Zero;

    public IReadOnlyList<string> Patterns { get; init; } = ["*"];

    public bool Recursive { get; init; } = true;

    /// <summary>Supprimer les dossiers devenus vides (jamais le dossier racine lui-même).</summary>
    public bool DeleteEmptyDirectories { get; init; } = true;

    /// <summary>Processus qui verrouillent ces fichiers : la cible est ignorée s'ils sont lancés.</summary>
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
