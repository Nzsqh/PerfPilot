namespace PerfPilot.Core.Processes;

public enum ProcessCategory
{
    SystemEssential,
    DriversHardware,
    Gaming,
    Background,
    Optional,
    Unknown,
}

public enum PerformanceImpact
{
    None,
    Low,
    Medium,
    High,
}

public enum SignatureStatus
{
    Unknown,
    Valid,
    Unsigned,
    Invalid,
}

/// <summary>Faits vérifiables sur un processus, utilisés pour la classification.</summary>
public sealed record ProcessFacts
{
    public required int Pid { get; init; }
    public required string Name { get; init; }

    /// <summary>Chemin complet de l'exécutable, null si inaccessible (processus protégé).</summary>
    public string? Path { get; init; }

    public string? Publisher { get; init; }
    public string? Description { get; init; }
    public SignatureStatus Signature { get; init; }
    public string? Signer { get; init; }
    public int SessionId { get; init; }
    public bool IsCurrentProcess { get; init; }
    public int ParentPid { get; init; }

    /// <summary>Services Windows hébergés par ce processus.</summary>
    public IReadOnlyList<string> HostedServices { get; init; } = [];

    /// <summary>Vrai si un processus protégé (jeu, anti-triche...) a ce processus pour parent.</summary>
    public bool IsParentOfProtected { get; init; }
}

/// <summary>Résultat de la classification d'un processus.</summary>
public sealed record ProcessAssessment(
    ProcessCategory Category,
    bool IsProtected,
    bool CanTerminate,
    string ReasonKey,
    string UsefulnessKey,
    bool IsSuspicious = false);
