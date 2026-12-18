namespace PerfPilot.Core.Processes;

/// <summary>
/// Classe les processus et décide s'ils peuvent être arrêtés.
/// Principe : un nom ne suffit JAMAIS. Les décisions s'appuient sur le chemin de l'exécutable,
/// la signature numérique (signataire vérifié), l'éditeur, la session et les dépendances
/// (services hébergés, processus enfants protégés). En cas de doute, on protège.
/// </summary>
public sealed class ProcessClassifier
{
    private readonly string _windowsDir;
    private readonly string[] _securityPaths;
    private readonly Func<IReadOnlySet<string>> _userGameExecutables;

    public ProcessClassifier(Func<IReadOnlySet<string>>? userGameExecutables = null, string? windowsDirectory = null)
    {
        _windowsDir = AppendSeparator(windowsDirectory ?? Environment.GetFolderPath(Environment.SpecialFolder.Windows));
        var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        _securityPaths =
        [
            AppendSeparator(Path.Combine(programData, @"Microsoft\Windows Defender")),
            AppendSeparator(Path.Combine(programFiles, "Windows Defender")),
            AppendSeparator(Path.Combine(programFiles, "Windows Defender Advanced Threat Protection")),
        ];
        _userGameExecutables = userGameExecutables ?? (() => new HashSet<string>(StringComparer.OrdinalIgnoreCase));
    }

    public ProcessAssessment Assess(ProcessFacts f)
    {
        if (f.IsCurrentProcess)
        {
            return Protect(ProcessCategory.Background, "proc.reason.self", "use.self");
        }

        if (f.Pid is 0 or 4 || (f.Path is null && KnownProcessCatalog.KernelPseudoProcesses.Contains(f.Name)))
        {
            return Protect(ProcessCategory.SystemEssential, "proc.reason.kernel", "use.system");
        }

        if (string.IsNullOrEmpty(f.Path))
        {
            // Impossible de vérifier le fichier : on ne prend aucun risque.
            return Protect(f.SessionId == 0 ? ProcessCategory.SystemEssential : ProcessCategory.Unknown, "proc.reason.noAccess", "use.unknown");
        }

        var path = f.Path;
        var inWindowsDir = path.StartsWith(_windowsDir, StringComparison.OrdinalIgnoreCase);
        var microsoftSigned = SignedBy(f, "Microsoft");

        // Sécurité : antivirus tiers ou Microsoft Defender.
        if (_securityPaths.Any(p => path.StartsWith(p, StringComparison.OrdinalIgnoreCase))
            || KnownProcessCatalog.SecurityVendors.Any(v => SignedOrPublishedBy(f, v)))
        {
            return Protect(ProcessCategory.SystemEssential, "proc.reason.security", "use.security");
        }

        // Anti-triche : le nom doit correspondre ET l'éditeur aussi.
        var antiCheat = KnownProcessCatalog.AntiCheat.Where(a => a.Name.Equals(f.Name, StringComparison.OrdinalIgnoreCase)).ToList();
        if (antiCheat.Count > 0)
        {
            return antiCheat.Any(a => SignedOrPublishedBy(f, a.Vendor))
                ? Protect(ProcessCategory.Gaming, "proc.reason.antiCheat", "use.antiCheat")
                : Suspicious("proc.reason.nameMismatch");
        }

        // Composants de Windows : le nom doit être accompagné du bon emplacement et d'une signature Microsoft.
        if (KnownProcessCatalog.WindowsCoreNames.Contains(f.Name))
        {
            return inWindowsDir && microsoftSigned
                ? Protect(ProcessCategory.SystemEssential, "proc.reason.windowsCore", "use.system")
                : Suspicious("proc.reason.impersonation");
        }

        if (inWindowsDir && microsoftSigned)
        {
            return Protect(ProcessCategory.SystemEssential, "proc.reason.windowsComponent", "use.system");
        }

        // Dépendances : un processus qui héberge des services Windows ne doit pas être tué.
        if (f.HostedServices.Count > 0)
        {
            return Protect(microsoftSigned ? ProcessCategory.SystemEssential : ProcessCategory.Background, "proc.reason.hostsServices", "use.service");
        }

        // Pilotes et composants matériels critiques.
        if (path.Contains(@"\DriverStore\", StringComparison.OrdinalIgnoreCase)
            || KnownProcessCatalog.CriticalHardwareVendors.Any(v => SignedOrPublishedBy(f, v)))
        {
            return Protect(ProcessCategory.DriversHardware, "proc.reason.driver", "use.driver");
        }

        // Launchers de jeux.
        if (KnownProcessCatalog.GameLaunchers.Any(l => l.Name.Equals(f.Name, StringComparison.OrdinalIgnoreCase) && SignedOrPublishedBy(f, l.Vendor)))
        {
            return Protect(ProcessCategory.Gaming, "proc.reason.launcher", "use.launcher");
        }

        // Jeux : profils de l'utilisateur ou dossiers d'installation de jeux connus.
        if (IsGame(f))
        {
            return Protect(ProcessCategory.Gaming, "proc.reason.game", "use.game");
        }

        if (f.IsParentOfProtected)
        {
            return Protect(ProcessCategory.Background, "proc.reason.parentOfProtected", "use.background");
        }

        if (KnownProcessCatalog.PeripheralVendors.Any(v => SignedBy(f, v)))
        {
            return Allow(ProcessCategory.DriversHardware, "proc.reason.peripheral", "use.peripheral");
        }

        var optional = KnownProcessCatalog.KnownOptional.FirstOrDefault(o => o.Name.Equals(f.Name, StringComparison.OrdinalIgnoreCase) && SignedBy(f, o.Vendor));
        if (optional.Name is not null)
        {
            return f.SessionId == 0
                ? Protect(ProcessCategory.Optional, "proc.reason.serviceSession", optional.UsefulnessKey)
                : Allow(ProcessCategory.Optional, "proc.reason.knownOptional", optional.UsefulnessKey);
        }

        if (f.SessionId == 0)
        {
            // Processus de service sans fenêtre utilisateur : à gérer via les services, pas en le tuant.
            return Protect(f.Signature == SignatureStatus.Valid ? ProcessCategory.Background : ProcessCategory.Unknown, "proc.reason.serviceSession", "use.service");
        }

        return f.Signature switch
        {
            SignatureStatus.Valid => Allow(ProcessCategory.Background, "proc.reason.signedBackground", "use.background"),
            SignatureStatus.Invalid => new ProcessAssessment(ProcessCategory.Unknown, false, true, "proc.reason.invalidSignature", "use.unknown", IsSuspicious: true),
            _ => Allow(ProcessCategory.Unknown, "proc.reason.unsigned", "use.unknown"),
        };
    }

    public bool IsGame(ProcessFacts f)
    {
        if (_userGameExecutables().Contains(f.Name + ".exe") || _userGameExecutables().Contains(f.Name))
        {
            return true;
        }

        if (f.Path is null || KnownProcessCatalog.NotGamesInGameFolders.Contains(f.Name))
        {
            return false;
        }

        return KnownProcessCatalog.GameInstallPathMarkers.Any(m => f.Path.Contains(m, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Estime l'impact sur les performances à partir des mesures réelles.</summary>
    public static PerformanceImpact EstimateImpact(double cpuPercent, long privateBytes, double gpuPercent, double diskBytesPerSecond, long totalRam)
    {
        var ramRatio = totalRam > 0 ? (double)privateBytes / totalRam : 0;
        if (cpuPercent >= 25 || gpuPercent >= 30 || ramRatio >= 0.15 || diskBytesPerSecond >= 20 * 1024 * 1024)
        {
            return PerformanceImpact.High;
        }

        if (cpuPercent >= 5 || gpuPercent >= 5 || ramRatio >= 0.05 || diskBytesPerSecond >= 2 * 1024 * 1024)
        {
            return PerformanceImpact.Medium;
        }

        if (cpuPercent >= 0.5 || gpuPercent >= 0.5 || privateBytes >= 200L * 1024 * 1024 || diskBytesPerSecond >= 100 * 1024)
        {
            return PerformanceImpact.Low;
        }

        return PerformanceImpact.None;
    }

    private static bool SignedBy(ProcessFacts f, string vendor) =>
        f.Signature == SignatureStatus.Valid
        && f.Signer is not null
        && f.Signer.Contains(vendor, StringComparison.OrdinalIgnoreCase);

    /// <summary>Utilisé uniquement pour PROTÉGER (jamais pour autoriser un arrêt).</summary>
    private static bool SignedOrPublishedBy(ProcessFacts f, string vendor) =>
        SignedBy(f, vendor) || (f.Publisher?.Contains(vendor, StringComparison.OrdinalIgnoreCase) ?? false);

    private static ProcessAssessment Protect(ProcessCategory category, string reason, string usefulness) =>
        new(category, IsProtected: true, CanTerminate: false, reason, usefulness);

    private static ProcessAssessment Allow(ProcessCategory category, string reason, string usefulness) =>
        new(category, IsProtected: false, CanTerminate: true, reason, usefulness);

    private static ProcessAssessment Suspicious(string reason) =>
        new(ProcessCategory.Unknown, IsProtected: true, CanTerminate: false, reason, "use.unknown", IsSuspicious: true);

    private static string AppendSeparator(string path) =>
        path.EndsWith(Path.DirectorySeparatorChar) ? path : path + Path.DirectorySeparatorChar;
}
