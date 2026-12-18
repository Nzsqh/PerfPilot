using Microsoft.Win32;

namespace PerfPilot.Core.Startup;

public enum StartupSource
{
    RegistryCurrentUser,
    RegistryLocalMachine,
    RegistryLocalMachine32,
    StartupFolderUser,
    StartupFolderCommon,
}

public sealed record StartupEntry
{
    public required string Name { get; init; }
    public required string Command { get; init; }
    public required StartupSource Source { get; init; }
    public required bool Enabled { get; init; }
    public string? ExecutablePath { get; init; }
    public string? Publisher { get; init; }

    /// <summary>Retard mesuré par Windows au démarrage (journal Diagnostics-Performance), si disponible.</summary>
    public TimeSpan? MeasuredDelay { get; init; }

    public bool RequiresAdmin => Source is StartupSource.RegistryLocalMachine or StartupSource.RegistryLocalMachine32 or StartupSource.StartupFolderCommon;

    /// <summary>Nom de la valeur dans la clé StartupApproved (nom de la valeur Run ou nom du fichier raccourci).</summary>
    public required string ApprovedValueName { get; init; }
}

/// <summary>Emplacement Windows "StartupApproved" utilisé par le Gestionnaire des tâches.</summary>
public sealed record ApprovedLocation(RegistryHive Hive, string KeyPath);
